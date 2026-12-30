namespace Redline;
internal static class Program {
    [STAThread]static void Main(){
        ApplicationConfiguration.Initialize();
        using var single=new Mutex(true,@"Local\REDLINE.POE2.100.Personal",out bool first);
        if(!first){MessageBox.Show("이미 실행 중이에요. Alt + Tab으로 REDLINE 창을 찾으세요.","REDLINE");return;}
        try {
            using var main=new MainWindow();Application.Run(main);
        }catch(Exception ex){
            MessageBox.Show("압축을 모두 풀고 REDLINE.exe와 같은 폴더에 실행 파일과 라이브러리가 있는지 확인하세요.\n문제가 계속되면 REDLINE-PC.html을 열어 주세요.\n\n오류 종류  "+ex.GetType().Name,"REDLINE",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
}
