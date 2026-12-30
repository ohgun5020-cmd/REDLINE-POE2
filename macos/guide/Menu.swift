import AppKit

extension Session {
    func menuNeedsUpdate(_ menu:NSMenu) {
        guard menu === self.menu else{return}
        menu.removeAllItems()
        func add(_ title:String,_ cmd:String="",_ checked:Bool=false,in parent:NSMenu?=nil)->NSMenuItem{
            let it=NSMenuItem(title:title,action:cmd.isEmpty ? nil:#selector(performMenu(_:)),keyEquivalent:"")
            it.isEnabled = !cmd.isEmpty
            it.representedObject=cmd
            it.target=self
            if checked {it.state = .on}
            (parent ?? menu).addItem(it)
            return it
        }
        func group(_ name:String,in parent:NSMenu?=nil)->NSMenu {
            let sub=NSMenu(title:name)
            sub.autoenablesItems=false
            let main=add(name,in:parent)
            main.isEnabled=true;main.submenu=sub
            return sub
        }
        _=add("POE2 길잡이    ·    \(book.zones.count)개 지역")
        _=add(enabled ? (pid>0 ? "GeForce NOW  ·  "+lastResult : "GeForce NOW 대기 중") : "일시 정지됨")
        menu.addItem(.separator())
        _=add("Tab으로 공략 표시","enabled",enabled)
        _=add("지역과 퀘스트 자동 인식","auto",automatic)
        if !screenGranted {_=add("화면 읽기 권한 허용…","screen")}
        let list=group("지역 선택   ·   "+zone.name)
        for a in 1...6 {
            let ids=book.zones.indices.filter{book.zones[$0].act==a}
            if ids.isEmpty{continue}
            let sub=group("\(a)장"+(a==zone.act ? "   •" : ""),in:list)
            for i in ids {_=add(book.zones[i].name,"z"+String(i),i==index,in:sub)}
        }
        let pages=group("퀘스트 선택   ·   "+zone.pages[page].quest)
        for (i,p) in zone.pages.enumerated(){_=add(p.quest+"   ·   "+p.goal,"p"+String(i),i==page,in:pages)}
        let settings=group("글자 크기와 배경")
        _=add("왼쪽 위","top",!prefs.bool(forKey:"lower"),in:settings)
        _=add("왼쪽 아래","bottom",prefs.bool(forKey:"lower"),in:settings)
        settings.addItem(.separator())
        for (i,title) in ["작은 글씨","큰 글씨 · 기본","더 큰 글씨"].enumerated() {
            _=add(title,"s"+String(i),prefs.integer(forKey:"scale")==i,in:settings)
        }
        settings.addItem(.separator())
        for (n,label) in [(0,"글자만   0%"),(1,"지도처럼   18%"),(2,"중간   42%"),(4,"선명하게   62% · 기본"),(3,"진하게   72%")] {
            _=add(label,"o"+String(n),prefs.integer(forKey:"opacity")==n,in:settings)
        }
        let src=group("공략 출처 열기")
        _=add("POE2DB   ·   \(zone.act)장 한국어 지역과 퀘스트","kr",in:src)
        _=add("AE Legion   ·   \(zone.act)장 진행 순서와 보스","ae",in:src)
        _=add("4장 탐색   ·   무기 조각","search",in:src)
        _=add("4장 룬 탐구자   ·   지도 조각","rune",in:src)
        _=add("4장 퀘스트별 공략   ·   GuíaPoE2","guia",in:src)
        menu.addItem(.separator())
        _=add("단축키와 사용 안내","help")
        _=add("Tab 감지 보조 모드…","monitor",prefs.bool(forKey:"useEvents"))
        _=add("길잡이 종료","quit")
    }
    @objc func performMenu(_ sender:NSMenuItem) {
        guard let k=sender.representedObject as? String else{return}
        func web(_ s:String){if let url=URL(string:s){NSWorkspace.shared.open(url)}}
        switch k {
        case "enabled":prefs.set(enabled,forKey:"paused");hide();sync()
        case "auto":
            prefs.set(automatic,forKey:"manual");sessionOverride=false;cancelScan()
            if automatic && !screenGranted {requestScreen()}
            note=automatic ? "자동 인식 대기":"수동 고정"
            if automatic {warmUp()}
        case "screen":
            requestScreen()
            if !screenGranted {web("x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")}
        case "monitor":
            if prefs.bool(forKey:"useEvents"){prefs.set(false,forKey:"useEvents")}
            else {
                if !CGPreflightListenEventAccess(){_=CGRequestListenEventAccess()}
                prefs.set(true,forKey:"useEvents")
            }
            if pid != 0 {setupKey()}
        case "top","bottom":prefs.set(k=="bottom",forKey:"lower")
        case "ae":web("https://aelegionbuilds.com/tools/route/act-\(zone.act)/")
        case "kr":web("https://poe2db.tw/kr/Act_\(zone.act)")
        case "search":web("https://poe2db.tw/kr/The_Search")
        case "rune":web("https://poe2db.tw/kr/The_Runeseeker")
        case "guia":web("https://guiapoe2.com/en/guias/campana-poe2-acto-4-misiones/")
        case "help":NSWorkspace.shared.open(resourceFolder.appendingPathComponent("사용 안내.txt"))
        case "quit":NSApp.terminate(nil);return
        default:
            guard let i=Int(k.dropFirst()) else{return}
            if k.first=="s" {prefs.set(i,forKey:"scale")}
            if k.first=="o" {prefs.set(i,forKey:"opacity")}
            if k.first=="z" || k.first=="p" {
                if k.first=="z" && book.zones.indices.contains(i){index=i;page=0;hits=[]}
                if k.first=="p" && zone.pages.indices.contains(i){page=i}
                prefs.set(true,forKey:"manual");manualChoice()
            }
        }
        paint()
        saveState()
    }
}
