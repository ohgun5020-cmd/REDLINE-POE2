import AppKit
import Darwin
let app = NSApplication.shared
app.setActivationPolicy(.accessory)
if CommandLine.arguments.contains("--qa"){
    try testGuide()
    exit(0)
}
let f=FileManager.default
try f.createDirectory(at:home,withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
let lockFD=open(home.appendingPathComponent("guide.lock").path,O_CREAT|O_RDWR,0o600)
guard lockFD>=0,flock(lockFD,LOCK_EX|LOCK_NB)==0 else{exit(0)}
prefs.register(defaults:["opacity":4, "scale":1])
let guide=try Book(guideURL)
let instance=Session(book:guide,url:guideURL)
app.delegate=instance
app.run()
