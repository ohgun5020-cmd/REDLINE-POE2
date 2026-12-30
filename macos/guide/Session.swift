import AppKit
import Carbon
import CoreGraphics

let prefs=UserDefaults.standard
let sig:OSType=0x504F4547
func hotKeyEvent(_ a:EventHandlerCallRef?,_ event:EventRef?,_ data:UnsafeMutableRawPointer?)->OSStatus {
    guard let event, let data else {return OSStatus(eventNotHandledErr)}
    var key=EventHotKeyID()
    let code=GetEventParameter(event,EventParamName(kEventParamDirectObject),EventParamType(typeEventHotKeyID),nil,MemoryLayout<EventHotKeyID>.size,nil,&key)
    guard code==noErr, key.signature==sig else {return OSStatus(eventNotHandledErr)}
    let session=Unmanaged<Session>.fromOpaque(data).takeUnretainedValue()
    session.handle(Int(key.id))
    return noErr
}

// Ignore brief releases when the two macOS key state sources change at different times.
struct TabEdge {
    private var down=false
    private var released:TimeInterval?
    mutating func hit(_ value:Bool,_ flags:CGEventFlags,at now:TimeInterval=ProcessInfo.processInfo.systemUptime)->Bool {
        guard value else {
            if down && released==nil {released=now}
            return false
        }
        if let t=released, now-t>=0.028 {down=false}
        released=nil
        guard !down else{return false}
        down=true
        return flags.intersection([.maskCommand,.maskControl,.maskShift,.maskAlternate]).isEmpty
    }
}

// All reads are tied to an explicit Tab open or a deliberate refresh, never a timer.
struct MapCycle {
    private(set) var generation=0
    private(set) var pending=false
    mutating func cancel(){generation+=1; pending=false}
    mutating func begin()->Int {generation+=1; pending=true; return generation}
    func valid(_ g:Int)->Bool {pending && g == generation}
    mutating func finish(_ g:Int)->Bool {
        guard valid(g) else {return false}
        pending=false
        return true
    }
}
final class Session:NSObject,NSApplicationDelegate,NSMenuDelegate {
    var book:Book
    var stamp:Date?
    var index=0, page=0
    var hits=[Int]()
    var sessionOverride=false
    var screenGranted=false, warmStarted=false, ready=false
    var open=false
    var reopen=false
    var lastToggle:TimeInterval = -1
    var activity:NSObjectProtocol?
    var lastCloseMS=0
    var note="지역 선택"
    var lastResult="대기",received=0,scans=0
    var edge=TabEdge()
    var pid:pid_t=0
    var cycle=MapCycle()
    var renderCount=0, requests=0
    var task:Task<Void,Never>?
    var poll:Timer?,pulse:Timer?
    var listener:Any?
    var hotKeys=[EventHotKeyRef]()
    var notifications=[NSObjectProtocol]()
    var status:NSStatusItem!
    let menu=NSMenu()
    let hud=InfoPanel()
    var observer:NSObjectProtocol?
    var sourceURL:URL
    var enabled:Bool { !prefs.bool(forKey:"paused") }
    var automatic:Bool { !prefs.bool(forKey:"manual") }
    var allowed:Bool {enabled && pid>0 && NSWorkspace.shared.frontmostApplication?.processIdentifier==pid}
    var zone:Zone {book.zones[index]}
    init(book:Book,url:URL){
        self.book=book;sourceURL=url
        stamp=try? url.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate
        index=book.id(prefs.string(forKey:"zone") ?? "킹스마치") ?? book.id("킹스마치") ?? 0
        if prefs.bool(forKey:"manual") {page=min(max(0,prefs.integer(forKey:"page")),book.zones[index].pages.count-1)}
        else if let t=prefs.string(forKey:"lastAutomaticPage") {page=book.zones[index].pages.firstIndex{$0.quest==t} ?? 0}
        super.init()
    }
    func applicationDidFinishLaunching(_ notification:Notification) {
        status=NSStatusBar.system.statusItem(withLength:NSStatusItem.variableLength)
        status.button?.image=NSImage(systemSymbolName:"map.fill",accessibilityDescription:"POE2 길잡이")
        status.button?.toolTip="POE2 길잡이 · 지역과 퀘스트"
        status.button?.title=" POE"
        status.button?.imagePosition = .imageLeading
        menu.delegate=self
        menu.autoenablesItems=false
        status.menu=menu
        var spec=EventTypeSpec(eventClass:OSType(kEventClassKeyboard),eventKind:UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(),hotKeyEvent,1,&spec,Unmanaged.passUnretained(self).toOpaque(),nil)
        let nc=NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.didActivateApplicationNotification,NSWorkspace.activeSpaceDidChangeNotification,NSWorkspace.didWakeNotification,NSWorkspace.sessionDidBecomeActiveNotification] {
            notifications.append(nc.addObserver(forName:name,object:nil,queue:.main){ [weak self] _ in self?.sync() })
        }
        for name in [NSWorkspace.willSleepNotification,NSWorkspace.sessionDidResignActiveNotification] {
            notifications.append(nc.addObserver(forName:name,object:nil,queue:.main){ [weak self] _ in self?.stop() })
        }
        observer=NotificationCenter.default.addObserver(forName:NSApplication.didChangeScreenParametersNotification,object:nil,queue:.main){[weak self] _ in self?.paint()}
        screenGranted=CGPreflightScreenCaptureAccess()
        sync()
        warmUp()
        var tick=0
        pulse=Timer.scheduledTimer(withTimeInterval:1,repeats:true){[weak self] _ in
            guard let self else{return}
            tick+=1
            if tick%3==0 {self.refreshPermission();self.reloadBook()}
            if self.pid != 0 && !self.allowed {self.sync()}
            if self.pid != 0 && self.open, let (_,title)=self.gameWindow(), !title.isEmpty && !poeTitle(title){self.hide()}
            if self.pid == 0 && self.enabled && tick%3==0 {self.sync()}
        }
        saveState()
        if !screenGranted && !prefs.bool(forKey:"askedScreen") && automatic && FileManager.default.fileExists(atPath:home.appendingPathComponent("request-ocr").path) {
            DispatchQueue.main.asyncAfter(deadline:.now()+0.6){self.requestScreen()}
        }
    }
    func applicationWillTerminate(_ note:Notification){stop()}
    // Synthetic Korean labels initialize Vision away from the game's first Tab.
    func warmUp(){
        guard !warmStarted, automatic, enabled else{return}
        warmStarted=true
        let b=book
        let sample=drawn(Sample(frame:NSRect(x:0,y:0,width:692,height:658)))
        DispatchQueue.global(qos:.userInitiated).async {
            let scan=try? Reader.read(sample,book:b)
            DispatchQueue.main.async {
                self.ready=true
                if self.scans==0 {self.lastResult=(scan?.area==b.id("킹스마치")) ? "인식 준비 완료":"인식 준비됨"}
                self.saveState()
            }
        }
    }
    func requestScreen(){
        prefs.set(true,forKey:"askedScreen")
        if !CGPreflightScreenCaptureAccess(){_ = CGRequestScreenCaptureAccess()}
        refreshPermission()
    }
    func refreshPermission(){
        let p=CGPreflightScreenCaptureAccess()
        if screenGranted != p {
            screenGranted=p
            if !p {cancelScan()}
            if p {warmUp()}
            saveState()
        }
    }
    func reloadBook() {
        let date=try? sourceURL.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate
        guard stamp != date,let b=try? Book(sourceURL) else{return}
        let z=zone.name
        stamp=date
        cancelScan()
        book=b;index=book.id(z) ?? 0
        page=min(page,zone.pages.count-1);hits=[]
        if open{paint()}
        saveState()
    }
    func saveState(){
        // Only coarse status and known guide entries, no screenshots, recognized text or input stream.
        let state:[String:Any]=["screenPermission":screenGranted,"inGeForce":pid != 0,"automatic":automatic,"enabled":enabled,
            "version":"2.0","pending":cycle.pending,"requests":requests,"draws":renderCount,"readMode":"single",
            "contrast":prefs.integer(forKey:"opacity"),"typeScale":prefs.integer(forKey:"scale"),
            "ready":ready,"closeMs":lastCloseMS,"shown":open && hud.isVisible && hud.alphaValue>0,"knownZones":book.zones.count,"knownPages":book.pageCount,
            "guide":zone.name,"topic":zone.pages[page].quest,"status":lastResult,
            "tabCount":received,"reads":scans,"keyMode":listener == nil ? "Tab only":"monitor",
            "frontShortcuts":hotKeys.count, "onActiveSpace":hud.isOnActiveSpace,
            "panelLevel":hud.level.rawValue,"clickThrough":hud.ignoresMouseEvents]
        if let out=try? JSONSerialization.data(withJSONObject:state,options:[.prettyPrinted,.sortedKeys]){
            try? out.write(to:home.appendingPathComponent("상태.json"),options:.atomic)
        }
    }
    func sync(){
        guard enabled,let app=NSWorkspace.shared.frontmostApplication,gfnIDs.contains(app.bundleIdentifier ?? "") else {
            if pid != 0 {stop()}
            return
        }
        if pid == app.processIdentifier {return}
        stop()
        pid=app.processIdentifier
        activity=ProcessInfo.processInfo.beginActivity(options:[.userInitiatedAllowingIdleSystemSleep,.latencyCritical],reason:"게임 중 Tab 지도에 맞춰 표시")
        setupKey()
        registerKeys()
        if reopen {
            reopen=false
            open=true
            // Restore only the card previously visible in this same game session.
            paint()
        }
        saveState()
    }
    func stop(){
        if open && hud.isVisible {reopen=true}
        pid=0
        if let activity {ProcessInfo.processInfo.endActivity(activity);self.activity=nil}
        open=false
        hud.alphaValue=0
        hud.orderOut(nil)
        cancelScan()
        poll?.invalidate();poll=nil
        if let listener {NSEvent.removeMonitor(listener);self.listener=nil}
        for k in hotKeys {UnregisterEventHotKey(k)}
        hotKeys=[]
        saveState()
    }
    func setupKey(){
        poll?.invalidate();poll=nil
        if let listener{NSEvent.removeMonitor(listener);self.listener=nil}
        if prefs.bool(forKey:"useEvents") && CGPreflightListenEventAccess() {
            listener=NSEvent.addGlobalMonitorForEvents(matching:.keyDown){ [weak self] e in
                guard e.keyCode==kVK_Tab && !e.isARepeat && e.modifierFlags.intersection([.control,.command,.option,.shift]).isEmpty else{return}
                self?.toggle()
            }
            if listener != nil {return}
        }
        edge=TabEdge()
        let pressed=CGEventSource.keyState(.combinedSessionState,key:CGKeyCode(kVK_Tab)) || CGEventSource.keyState(.hidSystemState,key:CGKeyCode(kVK_Tab))
        _=edge.hit(pressed,[.maskCommand])
        let timer=Timer(timeInterval:0.009,repeats:true){[weak self] _ in
            guard let self, self.pid>0 else{return}
            let down=CGEventSource.keyState(.combinedSessionState,key:CGKeyCode(kVK_Tab)) || CGEventSource.keyState(.hidSystemState,key:CGKeyCode(kVK_Tab))
            if self.edge.hit(down,down ? CGEventSource.flagsState(.combinedSessionState) : []) { self.toggle() }
        }
        timer.tolerance=0.001
        RunLoop.main.add(timer,forMode:.common)
        poll=timer
    }
    func registerKeys(){
        for (i,k) in [kVK_LeftArrow,kVK_RightArrow,kVK_UpArrow,kVK_DownArrow,kVK_Space].enumerated(){
            var key:EventHotKeyRef?
            let rc=RegisterEventHotKey(UInt32(k),UInt32(controlKey|shiftKey),EventHotKeyID(signature:sig,id:UInt32(i+1)),GetApplicationEventTarget(),0,&key)
            if rc==noErr,let key{hotKeys.append(key)}
        }
    }
    func cancelScan(){
        cycle.cancel()
        task?.cancel()
        task=nil
    }
    func toggle(){
        guard allowed else{return}
        let now=ProcessInfo.processInfo.systemUptime
        guard now-lastToggle>0.055 else{return}
        lastToggle=now
        received+=1
        // Closing never starts a scan. No stream frame from the prior map can reopen the panel.
        if open {hide();return}
        cancelScan()
        sessionOverride=false
        if !isSuitableWindow() {lastResult="다른 게임";hide();return}
        open=true
        if automatic && screenGranted {
            // The stream needs a moment to catch up. Render only the final result.
            startScan(delay:0.32)
        } else {
            note = automatic ? "최근 지역 · 권한 필요" : "수동 고정"
            paint()
        }
        saveState()
    }
    func hide(){
        let started=ProcessInfo.processInfo.systemUptime
        open=false;reopen=false;sessionOverride=false
        hud.alphaValue=0
        hud.orderOut(nil)
        cancelScan()
        lastCloseMS=Int((ProcessInfo.processInfo.systemUptime-started)*1000)
        saveState()
    }
    private func startScan(delay:Double) {
        guard open && allowed && !sessionOverride && automatic && screenGranted else{return}
        cancelScan()
        if !ready {warmUp()}
        let gen=cycle.begin(), expected=pid
        task=Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds:UInt64(delay*1e9))
            guard let self,!Task.isCancelled,self.cycle.valid(gen),self.open,self.allowed,self.pid==expected,
                  self.automatic,self.screenGranted,!self.sessionOverride else{return}
            self.requests+=1
            do {
                let r=try await Reader.capture(pid:expected,book:self.book)
                guard !Task.isCancelled,self.cycle.finish(gen),self.open,self.allowed,self.pid==expected else{return}
                self.task=nil;self.scans+=1
                self.accept(r)
            }catch{
                guard !Task.isCancelled,self.cycle.finish(gen),self.open,self.allowed,self.pid==expected else{return}
                self.task=nil
                if case GuideError.notGame=error {
                    self.lastResult="게임 창 이름 불일치";self.hide();return
                }
                self.lastResult="화면 읽기 실패"
                self.note="최근 지역 · 재확인 필요"
                self.paint()
                self.saveState()
            }
        }
    }
    func accept(_ r:Scan){
        guard open && allowed && !sessionOverride else{return}
        if let i=r.area {
            let changed=index != i
            index=i
            hits=r.matches
            let selection=zone.choose(hits,prior:changed ? nil:page)
            page=selection.index
            note=selection.kept ? "최근 목표" : hits.isEmpty ? "지역 인식" : "지역 · 목표 인식"
            lastResult=note
            if changed{prefs.set(zone.name,forKey:"zone")}
            prefs.set(zone.pages[page].quest,forKey:"lastAutomaticPage")
            paint()
        } else if r.signature {
            lastResult="지역명 미확인"
            note="최근 지역 · 재확인 필요"
            paint()
        } else {
            // No map was visible. Never flash an old card or schedule a second capture.
            lastResult="지도 미확인"
            hide()
        }
        saveState()
    }
    func handle(_ k:Int){
        guard allowed else{return}
        if k==5 {
            if open{hide()}else{sessionOverride=true;open=true;note="직접 보기";paint();saveState()}
            return
        }
        if k==4 {
            prefs.set(false,forKey:"manual");sessionOverride=false
            if !screenGranted{requestScreen()}
            if screenGranted{open=true;startScan(delay:0.05)}
            saveState()
            return
        }
        if k==3 {
            let order=hits+zone.pages.indices.filter{!hits.contains($0)}
            let pos=order.firstIndex(of:page) ?? 0
            page=order[(pos+1)%order.count]
        } else {
            index=(index+(k==1 ? -1:1)+book.zones.count)%book.zones.count
            page=0;hits=[]
        }
        manualChoice()
    }
    func manualChoice(){
        cancelScan()
        prefs.set(zone.name,forKey:"zone");prefs.set(page,forKey:"page")
        sessionOverride=true
        note=automatic ? "이번 지도 · 직접 선택":"수동 고정"
        if allowed {open=true;paint()}
        saveState()
    }
    // Window frame metadata places the panel on the game's display in full screen or windowed mode.
    func gameWindow()->(CGRect,String)?{
        guard pid>0,let rows=CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements],kCGNullWindowID) as? [[String:Any]] else{return nil}
        return rows.compactMap{ row -> (CGRect,String)? in
            guard (row[kCGWindowOwnerPID as String] as? Int)==Int(pid),
                  let b=row[kCGWindowBounds as String] as? NSDictionary,let rect=CGRect(dictionaryRepresentation:b),
                  rect.width>450,rect.height>280 else{return nil}
            return (rect,row[kCGWindowName as String] as? String ?? "")
        }.max{$0.0.width*$0.0.height < $1.0.width*$1.0.height}
    }
    func isSuitableWindow()->Bool {
        guard let (_,t)=gameWindow() else{return !screenGranted}
        return t.isEmpty || poeTitle(t)
    }
    func paint(){
        guard open && allowed, !cycle.pending,let first=NSScreen.screens.first else{return}
        var f=NSScreen.main?.frame ?? first.frame
        if let (b,t)=gameWindow() {
            if !t.isEmpty && !poeTitle(t){hide();return}
            f=NSRect(x:b.minX,y:first.frame.maxY-b.maxY,width:b.width,height:b.height)
        }
        let p=zone.pages[page]
        let more=hits.filter{$0 != page}.prefix(2).map{zone.pages[$0].quest}.joined(separator:"  ·  ")
        let zoom=max(0.94,min(1.15,f.width/1830))*CGFloat([0.86,1.0,1.17][max(0,min(2,prefs.integer(forKey:"scale")))])
        let width=min(f.width-32,450*zoom)
        let pageNumber=zone.pages.count==1 ? "" : "\(page+1) / \(zone.pages.count)"
        let alpha=CGFloat([0.0,0.18,0.42,0.72,0.62][max(0,min(4,prefs.integer(forKey:"opacity")))])
        var d=DisplayPage(page:p,status:note,siblings:more.isEmpty ? "":"함께 표시된 목표    "+more,pageNumber:pageNumber,opacity:alpha,zoom:zoom)
        var c=Card(width:width,model:d)
        if c.frame.height>f.height-24 {d.zoom *= (f.height-24)/c.frame.height;c=Card(width:width,model:d)}
        let x=f.minX+min(f.width*0.024,49)
        let top=f.maxY-max(10,min(f.height*(prefs.bool(forKey:"lower") ? 0.51:0.135),f.height-c.frame.height-12))
        let frame=NSRect(x:x,y:top-c.frame.height,width:width,height:c.frame.height).integral
        renderCount+=1
        hud.setFrame(frame,display:false,animate:false)
        hud.contentView=c
        hud.alphaValue=1
        if !hud.isVisible {hud.orderFrontRegardless()}
    }
}
