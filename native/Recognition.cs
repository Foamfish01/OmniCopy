using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Windows.Media.Ocr;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OmniCopy {
    internal static class Recognition {
        static T Wait<T>(IAsyncOperation<T> operation) {
            using(var done=new System.Threading.ManualResetEventSlim(false)){
                operation.Completed=(sender,status)=>done.Set();
                done.Wait();
                return operation.GetResults();
            }
        }
        // Invoke only on a worker thread. No screen access and no external service.
        internal static string Read(byte[] png,string preferred){
            var language=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(x=>
                !string.IsNullOrEmpty(preferred) && x.LanguageTag.StartsWith(preferred,StringComparison.OrdinalIgnoreCase));
            var engine=language!=null?OcrEngine.TryCreateFromLanguage(language):OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null){
                var first=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
                if(first!=null)engine=OcrEngine.TryCreateFromLanguage(first);
            }
            if(engine==null)throw new NotSupportedException("请先在 Windows 中安装所需语言的光学字符识别组件。");
            using(var input=new InMemoryRandomAccessStream()){
                using(var writer=new DataWriter(input)){
                    writer.WriteBytes(png);
                    Wait(writer.StoreAsync());
                    writer.DetachStream();
                }
                input.Seek(0);
                var decoder=Wait(BitmapDecoder.CreateAsync(input));
                if(Math.Max(decoder.PixelWidth,decoder.PixelHeight)>OcrEngine.MaxImageDimension)
                    throw new NotSupportedException("截图尺寸超出可识别范围，请缩小选区。");
                using(var bitmap=Wait(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied))){
                    var result=Wait(engine.RecognizeAsync(bitmap));
                    var lines=result.Lines.Select(line=>Regex.Replace(line.Text,@"(?<=[\u3400-\u9fff]) +(?=[\u3400-\u9fff，。！？；、])",""));
                    var text=string.Join("\n",lines);
                    return text.Substring(0,Math.Min(text.Length,90000));
                }
            }
        }
    }
}
