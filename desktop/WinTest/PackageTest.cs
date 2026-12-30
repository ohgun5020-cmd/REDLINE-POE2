using System.Diagnostics;
using System.IO.Compression;

namespace Redline;

// Only run against the package just built on an isolated CI runner.
internal static class PackageTest {
    internal static void TestZip(string package) {
        string temp=Directory.CreateTempSubdirectory("redline-check-").FullName;
        try {
            ZipFile.ExtractToDirectory(package,temp);
            var path=Path.Combine(temp,"REDLINE.exe");
            for(int n=0;n<2;n++) {
                var start=Stopwatch.StartNew();
                using var app=Process.Start(new ProcessStartInfo(path){WorkingDirectory=temp,UseShellExecute=false})
                    ??throw new InvalidOperationException("Cannot run REDLINE");
                try{
                    while(!app.HasExited && start.Elapsed.TotalSeconds<35){
                        app.Refresh();
                        if(app.MainWindowHandle!=0 && app.MainWindowTitle.Contains("REDLINE   v"))break;
                        Thread.Sleep(150);
                    }
                    if(app.HasExited || !app.MainWindowTitle.Contains("REDLINE   v") || !app.Responding)
                        throw new InvalidOperationException("Portable Windows UI unavailable");
                    Console.WriteLine($"Packaged Windows executable #{n+1} responsive after {start.ElapsedMilliseconds}ms");
                    if(n==0){
                        Thread.Sleep(4500);app.Refresh();
                        var cpu=app.TotalProcessorTime;
                        long bytes=app.WorkingSet64;
                        var sample=Stopwatch.StartNew();
                        Thread.Sleep(6000);app.Refresh();
                        double used=(app.TotalProcessorTime-cpu).TotalMilliseconds;
                        Console.WriteLine($"Idle {sample.ElapsedMilliseconds}ms CPU {used:F0}ms, RSS {bytes} -> {app.WorkingSet64} B");
                    }
                    if(!app.CloseMainWindow()||!app.WaitForExit(10000)||app.ExitCode!=0)
                        throw new InvalidOperationException("Windows app did not close normally");
                }finally{
                    if(!app.HasExited){app.Kill();app.WaitForExit();}
                }
            }
            using var process=Process.GetCurrentProcess();
            var catalog=new Catalog();
            using var ocr=new LocalOcr(Path.Combine(temp,"models"));
            foreach(bool en in new[]{false,true}){
                ocr.Prepare(en);
                process.Refresh();var cpu=process.TotalProcessorTime;
                long before=process.WorkingSet64;
                var diag=Diagnostics.Run(catalog,ocr,en);
                process.Refresh();
                Console.WriteLine($"Windows OCR {(en?"EN":"KO")} two samples {diag.Elapsed}ms CPU {(process.TotalProcessorTime-cpu).TotalMilliseconds:F0}ms RSS {before} -> {process.WorkingSet64} B lifetime peak {process.PeakWorkingSet64} B");
                if(!diag.Passed)throw new InvalidOperationException(diag.Report);
            }
        }finally{Directory.Delete(temp,true);}
    }
}
