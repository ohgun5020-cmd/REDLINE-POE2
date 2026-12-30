using SkiaSharp;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Text;
using System.Text.Json;

namespace Redline;

public sealed class LocalOcr:IDisposable {
    readonly InferenceSession detector;
    (InferenceSession Session,string[] Chars)? activeReader;
    string? activeLanguage;
    readonly string directory;
    readonly object sync=new();
    bool closed;
    public LocalOcr(string models) {
        directory=models;
        OrtEnv.Instance().DisableTelemetryEvents();
        detector=Open("detect");
    }
    InferenceSession Open(string lang) {
        using var config=new SessionOptions{
            ExecutionMode=ExecutionMode.ORT_SEQUENTIAL,GraphOptimizationLevel=GraphOptimizationLevel.ORT_ENABLE_ALL,
            InterOpNumThreads=1,IntraOpNumThreads=Math.Clamp(Environment.ProcessorCount/3,1,3),
            LogSeverityLevel=OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,EnableMemoryPattern=false,
            EnableCpuMemArena=false
        };
        config.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
        config.AddSessionConfigEntry("session.inter_op.allow_spinning","0");
        return new InferenceSession(Path.Combine(directory,lang+".onnx"),config);
    }
    (InferenceSession Session,string[] Chars) Reader(bool english) {
        string lang=english?"en":"ko";
        if(activeLanguage==lang && activeReader is { } pair)return pair;
        var chars=JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(directory,lang+".json")))!;
        if(chars is not { Length: > 0 })throw new InvalidDataException("인식 문자 사전이 비어 있습니다.");
        // The detector is shared. Only the selected recognizer stays resident.
        (InferenceSession Session,string[] Chars) next=(Open(lang),["",..chars," "]);
        activeReader?.Session.Dispose();
        activeLanguage=lang;
        activeReader=next;
        return next;
    }
    public void Prepare(bool english){lock(sync){ObjectDisposedException.ThrowIf(closed,this);Reader(english);}}
    public static SKBitmap Surface(int w,int h)=>new(new SKImageInfo(w,h,SKColorType.Bgra8888,SKAlphaType.Premul));
    static SKBitmap Resize(SKImage src,SKRectI box,int w,int h) {
        var result=Surface(w,h);
        using var c=new SKCanvas(result);
        c.Clear(SKColors.Black);
        c.DrawImage(src,new SKRect(box.Left,box.Top,box.Right,box.Bottom),new SKRect(0,0,w,h),new SKSamplingOptions(SKFilterMode.Linear,SKMipmapMode.None));
        return result;
    }
    static DenseTensor<float> Input(SKBitmap resized,bool det,int width=0,bool inverse=false) {
        int w=resized.Width,h=resized.Height,cols=Math.Max(w,width);
        var result=new DenseTensor<float>([1,3,h,cols]);
        var data=result.Buffer.Span;
        var pixels=resized.GetPixelSpan();
        int plane=h*cols;
        for(int y=0;y<h;y++){
            int row=y*resized.RowBytes;
            for(int x=0;x<w;x++){
                int src=row+4*x,i=y*cols+x;
                float b=pixels[src]/255f,g=pixels[src+1]/255f,r=pixels[src+2]/255f;
                if(det){data[i]=(b-.485f)/.229f;data[i+plane]=(g-.456f)/.224f;data[i+plane*2]=(r-.406f)/.225f;}
                else if(inverse){
                    float v=1-2*Math.Max(r,Math.Max(g,b));data[i]=data[i+plane]=data[i+plane*2]=v;
                }else{data[i]=2*b-1;data[i+plane]=2*g-1;data[i+plane*2]=2*r-1;}
            }
        }
        return result;
    }
    static IDisposableReadOnlyCollection<DisposableNamedOnnxValue> Run(InferenceSession sess,DenseTensor<float> input)=>
        sess.Run(new[]{NamedOnnxValue.CreateFromTensor(sess.InputMetadata.Keys.First(),input)});
    static List<SKRectI> Components(float[] mask,int w,int h,int rw,int rh) {
        var lines=new List<SKRectI>();
        const float low=.27f;int[] q=new int[w*h];
        float sx=(float)rw/w,sy=(float)rh/h;
        for(int start=0;start<mask.Length;start++){
            if(mask[start]<low)continue;
            int n=1,l=w,t=h,r=0,b=0;
            q[0]=start;float sum=mask[start];mask[start]=0;
            for(int k=0;k<n;k++){
                int loc=q[k],x=loc%w,y=loc/w;
                l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
                for(int ny=Math.Max(0,y-1);ny<=Math.Min(h-1,y+1);ny++)
                  for(int nx=Math.Max(0,x-1);nx<=Math.Min(w-1,x+1);nx++){
                    int pos=ny*w+nx;
                    if(mask[pos]<low)continue;
                    q[n++]=pos;sum+=mask[pos];mask[pos]=0;
                  }
            }
            int dh=b-t+1,dw=r-l+1;
            if(n<17||dw<6||dh<3||dw<dh*.65||dh*sy>Math.Max(76,rh*.14)||sum/n<.41f)continue;
            float delta=Math.Min(dh*.62f,(float)dw*dh/(dw+dh)*.76f);
            var box=new SKRectI(Math.Max(0,(int)((l-delta)*sx)),Math.Max(0,(int)((t-delta*.86f)*sy)),
                 Math.Min(rw,(int)Math.Ceiling((r+1+delta)*sx)),Math.Min(rh,(int)Math.Ceiling((b+1+delta*.86f)*sy)));
            if(box.Width>=10&&box.Height>=7)lines.Add(box);
        }
        // Join fragments of a single horizontal line, never neighboring columns.
        var groups=new List<SKRectI>();
        foreach(var box in lines.OrderBy(l=>l.Left)) {
            int idx=groups.FindLastIndex(a=>Math.Abs(a.MidY-box.MidY)<=.27*Math.Min(box.Height,a.Height)
                &&Math.Max(box.Height,a.Height)<1.65*Math.Min(box.Height,a.Height)
                &&box.Left-a.Right<=Math.Min(box.Height,a.Height)*.74);
            if(idx<0)groups.Add(box);
            else{var a=groups[idx];groups[idx]=new(Math.Min(a.Left,box.Left),Math.Min(a.Top,box.Top),Math.Max(a.Right,box.Right),Math.Max(a.Bottom,box.Bottom));}
        }
        return groups;
    }
    List<SKRectI> Detect(SKImage img,bool guide) {
        int w=img.Width,h=img.Height;
        int longest=guide?896:1216;
        float k=Math.Min(guide?1.60f:1.18f,(float)longest/Math.Max(w,h));
        int rw=Math.Max(32,(int)Math.Round(w*k/32)*32),rh=Math.Max(32,(int)Math.Round(h*k/32)*32);
        using var small=Resize(img,new SKRectI(0,0,w,h),rw,rh);
        using var output=Run(detector,Input(small,true));
        var data=output.First().AsTensor<float>();
        return Components(data.ToArray(),data.Dimensions[3],data.Dimensions[2],w,h);
    }
    static string Tone(SKBitmap bm){
        var bytes=bm.GetPixelSpan();
        long r=0,g=0,b=0,n=0;
        for(int j=0;j<bytes.Length;j+=4){
            byte blue=bytes[j],green=bytes[j+1],red=bytes[j+2];
            if(Math.Max(red,Math.Max(blue,green))<122)continue;
            n++;b+=blue;g+=green;r+=red;
        }
        if(n<6)return "plain";
        if(b>r*1.19&&b>g*1.13)return "magic";
        if(r>b*1.38&&g>b*1.30&&g>r*.82)return "rare";
        if(r>b*1.35&&r>g*1.20)return "unique";
        return "plain";
    }
    static (string text,float score) Decode(InferenceSession rec,string[] dict,SKBitmap small,int width,bool invert){
        using var output=Run(rec,Input(small,false,width,invert));
        var t=output.First().AsTensor<float>();
        int count=t.Dimensions[2];
        if(count!=dict.Length)throw new InvalidDataException("문자 사전과 인식 모델이 맞지 않습니다.");
        var data=((DenseTensor<float>)t).Buffer.Span;
        var sb=new StringBuilder();int prev=0,letters=0;float sum=0;
        for(int row=0;row<data.Length;row+=count){
            float max=data[row];int at=0;
            for(int j=1;j<count;j++){float val=data[row+j];if(val>max){max=val;at=j;}}
            if(at!=0&&at!=prev){sb.Append(dict[at]);letters++;sum+=max;}
            prev=at;
        }
        return(sb.ToString().Normalize(NormalizationForm.FormKC).Trim(),letters==0?0:sum/letters);
    }
    public static int Padding(int lineHeight)=>Math.Clamp((int)Math.Round(lineHeight*.17),2,9);
    static SKRectI Expand(SKRectI a,SKImage image,List<SKRectI> others){
        int extra=Padding(a.Height),above=extra,below=extra;
        foreach(var b in others){
            if(b.Right<=a.Left||b.Left>=a.Right)continue;
            if(b.Bottom<=a.Top)above=Math.Min(above,(a.Top-b.Bottom)/2);
            if(b.Top>=a.Bottom)below=Math.Min(below,(b.Top-a.Bottom)/2);
        }
        return new(Math.Max(a.Left-extra,0),Math.Max(a.Top-above,0),
            Math.Min(a.Right+extra,image.Width),Math.Min(a.Bottom+below,image.Height));
    }
    public ReadLine[] Read(SKBitmap screen,bool guide,bool english,float cx,float cy,CancellationToken cancel=default) {
        lock(sync) {
            ObjectDisposedException.ThrowIf(closed,this);
            cancel.ThrowIfCancellationRequested();
            var (rec,dict)=Reader(english);
            using var image=SKImage.FromBitmap(screen);
            var rects=Detect(image,guide);
            var result=new List<ReadLine>();
            var ranked=guide?rects.OrderBy(a=>a.Top+0.15*(screen.Width-a.Right)):
                rects.OrderBy(a=>Math.Max(0,Math.Abs(a.MidX-cx)-a.Width*.5)+Math.Abs(a.MidY-cy)*.40-Math.Min(42,a.Height)*3.0);
            // Keep stacked item title lines when the tooltip extends away from the cursor.
            // They are often above all the nearby modifiers in the inventory.
            var boxes=ranked.Take(guide?11:22).AsEnumerable();
            if(!guide){
                var headers=rects.Where(a=>a.Width>2.35f*a.Height&&a.Width<screen.Width*.70f&&rects.Any(b=>
                    b.Width>2f*b.Height&&Math.Abs(a.MidX-b.MidX)<Math.Max(24,a.Height*.78f)
                    &&Math.Abs(a.MidY-b.MidY)>.55f*a.Height&&Math.Abs(a.MidY-b.MidY)<1.75f*a.Height
                    &&Math.Abs(a.Height-b.Height)<.42f*a.Height))
                   .OrderByDescending(a=>a.Height).ThenBy(a=>a.Top);
                boxes=boxes.Concat(headers).Distinct().Take(28);
            }
            int retries=guide?1:4;
            foreach(var a in boxes){
                cancel.ThrowIfCancellationRequested();
                int rw=Math.Clamp((int)Math.Ceiling(48.0*a.Width/a.Height),24,1056);
                using var line=Resize(image,a,rw,48);
                int width=Math.Max(64,((rw+15)/16)*16);
                var best=Decode(rec,dict,line,width,false);
                bool mixed=best.text.Any(char.IsAsciiLetter)&&best.text.Any(c=>c is >= '가' and <= '힣');
                if(retries>0 && a.Width>a.Height*1.5 && (mixed || best.score<.875f)){
                    cancel.ThrowIfCancellationRequested();
                    retries--;
                    var box=Expand(a,image,rects);
                    int wider=Math.Clamp((int)Math.Ceiling(48.0*box.Width/box.Height),24,1056);
                    using var padded=Resize(image,box,wider,48);
                    var alt=Decode(rec,dict,padded,Math.Max(64,((wider+15)/16)*16),false);
                    if(alt.text.Length>=Math.Max(1,best.text.Length*3/4)&&alt.score>best.score)best=alt;
                }
                if(best.score<.81f&&a.Width>a.Height*1.5) {
                    cancel.ThrowIfCancellationRequested();
                    var high=Decode(rec,dict,line,width,true);
                    if(high.score>best.score)best=high;
                }
                if(best.text.Length>0&&best.score>.38)result.Add(new(best.text,best.score,a.Left,a.Top,a.Width,a.Height,Tone(line)));
            }
            return result.OrderBy(r=>r.Y).ThenBy(r=>r.X).ToArray();
        }
    }
    public void Dispose() {
        lock(sync){if(closed)return;closed=true;detector.Dispose();activeReader?.Session.Dispose();activeReader=null;activeLanguage=null;}
    }
}
