import Foundation

public struct TradeListing: Sendable, Identifiable {
    public let id: String
    public let amount: Double
    public let currency: String
    public let indexed: Date?
    public let itemLevel: Int?
    public let seller: String?
    public var baseType: String? = nil
    public var rarity: String? = nil
    public var socketCount: Int? = nil
    public var quality: Int? = nil
    public var corrupted: Bool? = nil
    public var mirrored: Bool? = nil
    public var uniqueName: String? = nil
    /// Price converted to Divine Orbs using poe.ninja rates, when known.
    public var divine: Double?
}

public struct TradeResult: Sendable {
    public let queryId: String
    public let total: Int
    public let listings: [TradeListing]
    public let search: RareSearch?
    public let league: String
    public var game: Game = .poe2

    public var webURL: URL { game.webURL(league: league, queryId: queryId) }
}

/// Official trade API (pathofexile.com/api/trade for PoE 1, api/trade2 for PoE 2), rate limited per GGG headers.
public actor TradeClient {
    public let game: Game
    private let session: URLSession
    private let userAgent: String
    public let limiter = RateLimiter(defaults: [
        "trade-search-request-limit": "5:10:60,15:60:300,30:300:1800",
        "trade-fetch-request-limit": "12:4:10,16:12:300",
    ])
    private var base: String { game.tradeAPI }

    public init(userAgent: String, game: Game = .poe2, session: URLSession = .shared) {
        self.game = game
        self.userAgent = userAgent
        self.session = session
    }

    public func leagues() async throws -> [String] {
        struct R: Decodable { struct L: Decodable { let id: String; let realm: String? }; let result: [L] }
        let (data, _) = try await request(URL(string: "\(base)/data/leagues")!, policy: nil)
        let realm = game.leagueRealm
        return try JSONDecoder().decode(R.self, from: data).result.filter { ($0.realm ?? realm) == realm }.map(\.id)
    }

    /// Runs `search`, auto-relaxing (when allowed) until at least `target` results or nothing left to relax.
    public func price(_ search: RareSearch, league: String, autoRelax: Bool, target: Int = 10, maxSearches: Int = 4,
                      currencyRates: [String: Double]) async throws -> TradeResult {
        var current = search
        var searches = 0
        while true {
            let (id, total, ids) = try await runSearch(current, league: league)
            searches += 1
            if autoRelax, total < target, searches < maxSearches, let next = current.relaxed(),
               !(current.queryJSON() as NSDictionary).isEqual(to: next.queryJSON()) {
                current = next
                continue
            }
            let listings = try await fetch(Array(ids.prefix(10)), queryId: id, rates: currencyRates)
            return TradeResult(queryId: id, total: total, listings: listings, search: current, league: league, game: game)
        }
    }

    /// Plain search by unique name / base type (uniques, gems, anything poe.ninja lacks).
    public func remainingDelay() async -> TimeInterval {
        let search=await limiter.secondsBlocked("trade-search-request-limit")
        let fetch=await limiter.secondsBlocked("trade-fetch-request-limit")
        return max(search,fetch)
    }

    public func priceByName(name: String?, type: String?, gemLevel: Int?, corrupted: Bool, links: Int? = nil, league: String,
                            status: String, currencyRates: [String: Double]) async throws -> TradeResult {
        var misc: [String: Any] = ["corrupted": ["option": corrupted ? "true" : "false"]]
        if let g = gemLevel { misc["gem_level"] = ["min": g] }
        var filters: [String: Any] = ["misc_filters": ["filters": misc]]
        if let links { filters["socket_filters"] = ["filters": ["links": ["min": links]]] }
        var query: [String: Any] = ["status": ["option": status], "stats": [["type": "and", "filters": []]],
                                    "filters": filters]
        if let name { query["name"] = name }
        if let type { query["type"] = type }
        let (id, total, ids) = try await runSearch(["query": query, "sort": ["price": "asc"]], league: league)
        let listings = try await fetch(Array(ids.prefix(10)), queryId: id, rates: currencyRates)
        return TradeResult(queryId: id, total: total, listings: listings, search: nil, league: league, game: game)
    }

    func runSearch(_ search: RareSearch, league: String) async throws -> (String, Int, [String]) {
        try await runSearch(search.queryJSON(), league: league)
    }

    func runSearch(_ json: [String: Any], league: String) async throws -> (String, Int, [String]) {
        let body = try JSONSerialization.data(withJSONObject: json)
        let (data, _) = try await request(game.searchURL(league: league), policy: "trade-search-request-limit", body: body)
        struct R: Decodable { let id: String; let total: Int?; let result: [String] }
        let r = try JSONDecoder().decode(R.self, from: data)
        return (r.id, r.total ?? r.result.count, r.result)
    }

    func fetch(_ ids: [String], queryId: String, rates: [String: Double]) async throws -> [TradeListing] {
        guard !ids.isEmpty else { return [] }
        let realm = game.realm.map { "&realm=\($0)" } ?? ""
        let url = URL(string: "\(base)/fetch/\(ids.joined(separator: ","))?query=\(queryId)\(realm)")!
        let (data, _) = try await request(url, policy: "trade-fetch-request-limit")
        struct R: Decodable {
            struct Entry: Decodable {
                struct Listing: Decodable {
                    struct Price: Decodable { let amount: Double; let currency: String }
                    struct Account: Decodable { let name: String? }
                    let indexed: String?; let price: Price?; let account: Account?
                }
                struct Item: Decodable {
                    let ilvl: Int?
                    let rarity: String?
                    let name: String?
                    let typeLine: String?
                    let baseType: String?
                    let corrupted: Bool?
                    let mirrored: Bool?
                    struct Socket: Decodable {}
                    let sockets: [Socket]?
                    struct Property: Decodable {
                        let name: String
                        let values: [[Scalar]]?
                        struct Scalar: Decodable {
                            let text: String?
                            init(from decoder: Decoder) throws {
                                let c=try decoder.singleValueContainer()
                                text=try? c.decode(String.self)
                            }
                        }
                    }
                    let properties: [Property]?
                    var quality: Int? {
                        for p in properties ?? [] where p.name.lowercased().contains("quality") {
                            if let value=p.values?.first?.first?.text,let n=TextUtil.numbers(in:value).first, n>=0,n<=100 {return Int(n)}
                        }
                        return nil
                    }
                }
                let id: String; let listing: Listing; let item: Item?
            }
            let result: [Entry?]
        }
        let iso = ISO8601DateFormatter()
        return try JSONDecoder().decode(R.self, from: data).result.compactMap { e in
            guard let e, let p = e.listing.price else { return nil }
            return TradeListing(id: e.id, amount: p.amount, currency: p.currency,
                                indexed: e.listing.indexed.flatMap { iso.date(from: $0) },
                                itemLevel: e.item?.ilvl, seller: e.listing.account?.name,
                                baseType: e.item?.baseType ?? e.item?.typeLine, rarity: e.item?.rarity,
                                socketCount: e.item?.sockets?.count, quality: e.item?.quality,
                                corrupted: e.item?.corrupted, mirrored: e.item?.mirrored, uniqueName:e.item?.name,
                                divine: rates[p.currency].map { $0 * p.amount })
        }
    }

    private func request(_ url: URL, policy: String?, body: Data? = nil) async throws -> (Data, HTTPURLResponse) {
        if let policy {
            let blocked = await limiter.secondsBlocked(policy)
            if blocked > 15 { throw PriceError.rateLimited(blocked) }
            try await limiter.acquire(policy)
        }
        var req = URLRequest(url: url)
        req.setValue(userAgent, forHTTPHeaderField: "User-Agent")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        req.timeoutInterval = 20
        if let body {
            req.httpMethod = "POST"
            req.httpBody = body
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        }
        let (data, resp) = try await session.data(for: req)
        guard let http = resp as? HTTPURLResponse else { throw PriceError.api("No response") }
        if let policy { await limiter.update(policy, headers: http.allHeaderFields, status: http.statusCode) }
        if http.statusCode == 429 {
            throw PriceError.rateLimited(await limiter.secondsBlocked(policy ?? ""))
        }
        guard http.statusCode == 200 else {
            struct E: Decodable { struct Inner: Decodable { let message: String }; let error: Inner }
            if let e = try? JSONDecoder().decode(E.self, from: data) { throw PriceError.api("Trade API: \(e.error.message)") }
            throw PriceError.http(http.statusCode, url.absoluteString)
        }
        return (data, http)
    }
}
