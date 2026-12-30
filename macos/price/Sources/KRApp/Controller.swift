import AppKit
import Carbon.HIToolbox
import PoECore

@MainActor final class Controller:NSObject,NSApplicationDelegate,NSMenuDelegate {
    private var status:NSStatusItem!
    private let model=PanelModel()
    private var panel:ResultPanel!
    private let root=FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask)[0].appendingPathComponent("PoEPriceCheck KR")
    private lazy var market=Market(root)
    private let ocr=LocalOCR()
    private var dictionary:DictionaryKR!
    private var league=UserDefaults.standard.string(forKey:"league") ?? challenge
    private var current=challenge
    private var task:Task<Void,Never>?
    private var activeItem:ParsedItem?
    private var scope=ListingScope.instant
    private var key:HotKey?
    private var activePID:pid_t?
    private var timer:Timer?
    private var pollTimer:Timer?
    private var held=false
    private var lastFire:TimeInterval = -1
    private var triggers=0, sources=0, prices=0, count=0
    private var recognized=0, unreadable=0, noMatches=0, cooldowns=0
    private var band:PriceBand {PriceBand(rawValue:UserDefaults.standard.integer(forKey:"band10")) ?? .campaign}
    private var phase="starting",warmup="pending"
    private var access=false, manual=false
    private var previous=Data()
    private var preset:Int {
        let i=UserDefaults.standard.integer(forKey:"hotkey")
        return HotKey.presets.indices.contains(i) ? i : 0
    }
    private var combo:HotKey.Combo {HotKey.presets[preset]}
    private var comboLabel:String {preset==0 ? "Ctrl + D" : combo.title}

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)
        try? FileManager.default.createDirectory(at:root,withIntermediateDirectories:true)
        status=NSStatusBar.system.statusItem(withLength:NSStatusItem.variableLength)
        status.button?.title="시세"
        status.button?.toolTip="POE 2 · PoEPriceCheck KR"
        let menu=NSMenu()
        menu.delegate=self
        status.menu=menu
        panel=ResultPanel(model:model)
        panel.onDismiss={ [weak self] in
            self?.task?.cancel()
            self?.task=nil
            self?.manual=false
            self?.activeItem=nil
            self?.scope = .instant
            self?.record()
        }
        model.close={ [weak self] in self?.panel.dismiss() }
        model.searchByName={ [weak self] in self?.lookup() }
        model.choose={ [weak self] selection in self?.refine(selection) }
        do {
            dictionary=try DictionaryKR(Bundle.main.resourceURL!.appendingPathComponent("ko2"))
        } catch {
            phase="data-error";record()
            let a=NSAlert()
            a.messageText="아이템 사전을 열 수 없어요"
            a.informativeText="PoEPriceCheck KR 앱의 리소스를 확인해 주세요."
            a.runModal();NSApp.terminate(nil)
            return
        }
        phase="ready"
        NSWorkspace.shared.notificationCenter.addObserver(self,selector:#selector(changed),name:NSWorkspace.didActivateApplicationNotification,object:nil)
        refresh()
        timer=Timer.scheduledTimer(withTimeInterval:1.5,repeats:true) { [weak self] _ in MainActor.assumeIsolated { self?.refresh() } }
        Task {
            current=await market.current()
            if UserDefaults.standard.string(forKey:"league") == nil {league=current}
            await warm()
        }
        if let sample=LocalOCR.sample() {
            Task {
                warmup=await ocr.prime(sample,dictionary:dictionary) ? "passed":"unconfirmed"
                record()
            }
        }
        if !access && !UserDefaults.standard.bool(forKey:"requested") {
            UserDefaults.standard.set(true,forKey:"requested")
            DispatchQueue.main.asyncAfter(deadline:.now()+0.45) { [weak self] in
                if !CGPreflightScreenCaptureAccess() { _=CGRequestScreenCaptureAccess() }
                self?.refresh()
            }
        }
    }
    private func warm() async {
        let l=league
        let total=await market.warm(l)
        if league==l {count=total;record()}
    }
    @objc private func changed() {refresh()}
    private func refresh() {
        access=CGPreflightScreenCaptureAccess()
        let pid=gamePID()
        if pid != activePID {
            if !manual {panel.dismiss()}
            activePID=pid
            bind()
        }
        record()
    }
    private func bind() {
        key=nil;pollTimer?.invalidate();pollTimer=nil;held=false
        guard activePID != nil else {return}
        key=HotKey(combo){ [weak self] in self?.fire() }
        if preset == 0 {
            // GeForce NOW may capture the hotkey. Check only the requested combination during play.
            pollTimer=Timer.scheduledTimer(withTimeInterval:0.024,repeats:true) { [weak self] _ in
                MainActor.assumeIsolated {
                guard let self else {return}
                let mask:CGEventFlags=[.maskControl,.maskCommand,.maskAlternate,.maskShift]
                let ctrl = CGEventSource.flagsState(.combinedSessionState).intersection(mask) == .maskControl
                let down = ctrl && (CGEventSource.keyState(.combinedSessionState,key:CGKeyCode(kVK_ANSI_D)) || CGEventSource.keyState(.hidSystemState,key:CGKeyCode(kVK_ANSI_D)))
                if down && !self.held {self.fire()}
                self.held=down
                }
            }
        }
    }
    // Fixed fields only. Never write a screenshot, OCR line, seller or a search query to disk.
    private func record() {
        let obj:[String:Any]=["version":"1.4","gameVersion":"POE2 1.0","priceBand":band.rawValue,"recognizedCount":recognized,"unreadableCount":unreadable,"noListingCount":noMatches,"cooldownCount":cooldowns,"screenPermission":access,"gameFront":activePID != nil,"hotkey":comboLabel,"registered":key != nil,"triggerCount":triggers,"sourceCount":sources,"pricedCount":prices,"phase":phase,"league":league,"indexCount":count,"showing":panel?.isVisible == true,"ocrTest":warmup]
        if let buf=try? JSONSerialization.data(withJSONObject:obj,options:[.sortedKeys]),buf != previous {
            previous=buf
            try? buf.write(to:root.appendingPathComponent("status.json"),options:.atomic)
        }
    }
    private func fire() {
        let now=ProcessInfo.processInfo.systemUptime
        guard let pid=gamePID(),pid==activePID,now-lastFire>0.5, let first=NSScreen.screens.first else{return}
        if task != nil && model.card.busy {return}
        lastFire=now
        let point=NSEvent.mouseLocation
        let screen=NSScreen.screens.first(where:{$0.frame.contains(point)}) ?? first
        panel.dismiss()
        manual=false
        triggers+=1
        phase="reading";model.league=leagueName(league)
        model.card=Card()
        panel.show(near:point,tooltipCenterX:nil,on:screen)
        record()
        task=Task {
            do {
                // Let GeForce NOW finish fading in its tooltip before the single capture.
                try await Task.sleep(nanoseconds:110_000_000)
                let parsed = try await inspect(pid,point,first.frame.maxY)
                try Task.checkCancellation()
                guard gamePID()==pid else { panel.dismiss();return }
                recognized += 1
                if let x=parsed.1 {panel.reposition(tooltipCenterX:x,on:screen)}
                try await showPrice(parsed.0)
            } catch { fail(error) }
        }
    }
    private func inspect(_ pid:pid_t,_ point:CGPoint,_ top:CGFloat) async throws -> (ParsedItem,CGFloat?) {
        let frame=try await GameFrame.capture(pid:pid,point:point,top:top)
        try Task.checkCancellation()
        sources+=1; phase="ocr";record()
        return try await ocr.inspect(frame,dictionary:dictionary)
    }
    private func refine(_ selection:PriceChoice) {
        guard var item=activeItem,panel.isVisible,!model.card.busy else{return}
        var compare:Card?
        switch selection {
        case .scope(let value):compare=model.card;scope=value
        case .level(let value):item.itemLevel=value
        case .quality(let value):
            item.quality=value
            item.properties.removeValue(forKey:"Unknown Quality")
        case .sockets(let value):item.properties["Augment sockets"]=value.map{String($0)}
        case .type(let base):
            guard dictionary.variants(item).contains(base) else{return}
            item.baseType=base;item.category=dictionary.data.category(forBase:base)
            item.properties.removeValue(forKey:"Ambiguous type")
        }
        task?.cancel()
        task=Task {do {try await showPrice(item,additional:true,compare:compare)} catch {fail(error)}}
    }
    private func showPrice(_ item:ParsedItem,additional:Bool=false,compare:Card?=nil) async throws {
        try Task.checkCancellation()
        activeItem=item
        phase="lookup";record()
        let loading = compare == nil ? "시세 조회 중" : scope.label+" · 조회 중"
        model.card=Card(title:dictionary.title(item),headline:loading,rarity:item.rarity)
        var result=try await market.price(item,dictionary:dictionary,league:league,band:band,scope:scope)
        try Task.checkCancellation()
        if let compare {result.compareWith(compare)}
        model.card=result
        phase=result.hasQuote ? "result":"no-listings"
        if !manual && !additional && !result.hasQuote {noMatches+=1}
        if !manual && !additional && phase=="result" {prices+=1}
        record()
    }
    private func fail(_ error:Error) {
        guard !Task.isCancelled else {return}
        var t="시세를 불러오지 못했어요"
        var help="인터넷 연결을 확인하고 잠시 후 다시 시도해 주세요."
        phase="network-error"
        switch error {
        case GameError.access:
            phase="permission";t="화면 읽기 권한이 필요해요";help="메뉴 막대의 ‘시세’ → ‘화면 읽기 설정’에서 PoEPriceCheck KR을 켜 주세요."
        case GameError.game,GameError.cursor:
            phase="window";t="게임 창을 확인해 주세요";help="지포스 나우의 패스 오브 엑자일 2에서 아이템 위에 마우스를 올려 주세요."
        case GameError.tooltip:
            unreadable+=1;phase="unreadable";t="아이템 이름을 읽지 못했어요";help="소지품이나 창고에서 아이템 설명이 전부 뜨면 \(comboLabel)를 누르세요. 아래에서 이름을 직접 입력해도 돼요."
        case PriceError.rateLimited(let seconds):
            cooldowns+=1;phase="cooldown";t="거래소 조회가 잠시 제한됐어요";help="약 \(max(1,Int(ceil(seconds))))초 후 다시 시도해 주세요."
        default:
            if model.card.title=="아이템 확인 중" {
                phase="read-error";t="게임 화면을 읽지 못했어요";help="게임 창과 화면 읽기 권한을 확인해 주세요."
            }
        }
        model.card=Card(title:model.card.title=="아이템 확인 중" ? "POE 2" : model.card.title,headline:t,details:help,busy:false)
        if phase=="unreadable" {model.card.canSearchByName=true}
        if let item=activeItem,item.rarity != .currency,phase=="network-error" || phase=="cooldown" {model.card.scope=scope}
        record()
    }
    func menuNeedsUpdate(_ menu:NSMenu) {
        menu.removeAllItems()
        @discardableResult func add(_ title:String,_ action:Selector?=nil, to dest:NSMenu?=nil)->NSMenuItem {
            let item=NSMenuItem(title:title,action:action,keyEquivalent:"")
            item.target=self
            (dest ?? menu).addItem(item)
            return item
        }
        add("PoEPriceCheck KR  ·  \(comboLabel)")
        add(access ? (warmup=="pending" ? "한글 인식 준비 중…" : (activePID == nil ? "지포스 나우 대기 중" : "게임 내 아이템에 마우스를 올려 주세요")) : "화면 읽기 권한 필요")
        if activePID != nil && key == nil && preset != 0 {add("다른 단축키를 선택해 주세요.")}
        menu.addItem(.separator())
        add("이름으로 시세 검색…",#selector(lookup))
        let sub=NSMenu()
        add("리그 · \(leagueName(league))").submenu=sub
        let choices=["",current,"HC "+current,"Standard","Hardcore","Early Access","HC Early Access"]
        let selected=UserDefaults.standard.string(forKey:"league") ?? ""
        for option in choices {
            let item=add(option.isEmpty ? "시즌 자동 선택" : leagueName(option),#selector(selectLeague(_:)),to:sub)
            item.representedObject=option
            item.state = option == selected ? .on : .off
        }
        let bands=NSMenu()
        add("가격 등급 · \(band.label)").submenu=bands
        for option in PriceBand.allCases {
            let item=add(option.title,#selector(selectBand(_:)),to:bands)
            item.tag=option.rawValue
            item.state=option==band ? .on:.off
        }
        let keys=NSMenu()
        add("단축키 · \(comboLabel)").submenu=keys
        for (i,h) in HotKey.presets.enumerated() {
            let item=add(i == 0 ? "Ctrl + D" : h.title,#selector(selectKey(_:)),to:keys)
            item.tag=i
            item.state = i == preset ? .on : .off
        }
        menu.addItem(.separator())
        add(access ? "화면 읽기 설정…   ✓" : "화면 읽기 설정…",#selector(privacy))
        add("사용 방법",#selector(help))
        add("시세 앱 종료",#selector(quit))
    }
    @objc private func selectBand(_ sender:NSMenuItem) {
        guard let selected=PriceBand(rawValue:sender.tag) else {return}
        panel.dismiss()
        UserDefaults.standard.set(selected.rawValue,forKey:"band10")
        record()
    }
    @objc private func selectKey(_ sender:NSMenuItem) {
        UserDefaults.standard.set(sender.tag,forKey:"hotkey")
        bind();record()
    }
    @objc private func selectLeague(_ sender:NSMenuItem) {
        guard let l=sender.representedObject as? String else {return}
        panel.dismiss()
        if l.isEmpty {UserDefaults.standard.removeObject(forKey:"league");league=current}
        else {UserDefaults.standard.set(l,forKey:"league");league=l}
        count=0;record()
        Task {await warm()}
    }
    @objc private func lookup() {
        panel.dismiss()
        manual=true
        let alert=NSAlert()
        alert.messageText="아이템 이름으로 시세 검색"
        alert.informativeText="화폐는 ‘제왕 3개’, 흰템은 ‘전쟁광 활 82렙 3홈 25%’처럼 입력하세요. 고유 아이템은 이름으로 검색한 뒤 종류를 고를 수 있어요."
        let input=NSTextField(frame:NSRect(x:0,y:0,width:320,height:28))
        input.placeholderString="제왕 3개, 전쟁광 활 82렙 3홈, 슬리버텅"
        alert.accessoryView=input
        alert.addButton(withTitle:"검색")
        alert.addButton(withTitle:"취소")
        NSApp.activate(ignoringOtherApps:true)
        alert.window.initialFirstResponder=input
        guard alert.runModal() == .alertFirstButtonReturn else {manual=false;return}
        guard let screen=NSScreen.main else {return}
        model.league=leagueName(league)
        model.card=Card()
        panel.show(near:NSEvent.mouseLocation,tooltipCenterX:nil,on:screen)
        guard !input.stringValue.isEmpty,let item=dictionary.manualLookup(input.stringValue) else {
            model.card=Card(title:"이름 검색",headline:"사전에서 찾지 못했어요",details:"정확한 아이템 이름으로 다시 검색해 주세요.",busy:false)
            return
        }
        task=Task {do {try await showPrice(item)} catch {fail(error)}}
    }
    @objc private func privacy() {
        if !access {_=CGRequestScreenCaptureAccess()}
        if let url=URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") {NSWorkspace.shared.open(url)}
    }
    @objc private func help() {
        if let url=Bundle.main.url(forResource:"사용 안내",withExtension:"txt") {NSWorkspace.shared.open(url)}
    }
    @objc private func quit(){NSApp.terminate(nil)}
}

@main enum App {
    @MainActor static func main() {
        let app=NSApplication.shared
        let controller=Controller()
        app.delegate=controller
        withExtendedLifetime(controller) {app.run()}
    }
}
