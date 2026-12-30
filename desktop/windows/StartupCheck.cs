namespace Redline;

internal static class StartupCheck {
    internal static bool Missing(string relative)=>!File.Exists(Path.Combine(AppContext.BaseDirectory,relative));
    internal static string? Ocr(bool english) {
        string lang=english?"en":"ko";
        foreach(string dll in new[]{"onnxruntime.dll","onnxruntime_providers_shared.dll"})
            if(Missing(dll))return $"{dll} 누락 · 전체 압축 해제 필요 / 복사 조회 가능";
        foreach(string file in new[]{"detect.onnx",lang+".onnx",lang+".json"})
            if(Missing(Path.Combine("models",file)))return $"models/{file} 누락 · 전체 압축 해제 필요 / 복사 조회 가능";
        foreach(string dll in new[]{"vcruntime140.dll","vcruntime140_1.dll","msvcp140.dll","msvcp140_1.dll"})
            if(!File.Exists(Path.Combine(Environment.SystemDirectory,dll))&&Missing(dll))
                return $"{dll} 누락 · Microsoft VC++ x64 확인 / 복사 조회 가능";
        return null;
    }
}
