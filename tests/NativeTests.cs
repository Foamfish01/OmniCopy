using System;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using OmniCopy;

internal class NativeTests {
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWindowStation(string name,uint flags,uint access,IntPtr security);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetProcessWindowStation(IntPtr handle);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
    static void Assert(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("ok - "+label);}
    static bool Isolate(){
        // Ephemeral private window station. Never run clipboard tests against the interactive desktop.
        var station=CreateWindowStation("OmniTests"+Guid.NewGuid().ToString("N"),0,0x37,IntPtr.Zero);
        if(station==IntPtr.Zero){Console.WriteLine("Create station error: "+Marshal.GetLastWin32Error());return false;}
        if(!SetProcessWindowStation(station)){
            Console.WriteLine("Station error: "+Marshal.GetLastWin32Error());return false;
        }
        var desktop=CreateDesktop("Test",IntPtr.Zero,IntPtr.Zero,0,0xC3,IntPtr.Zero);
        if(desktop==IntPtr.Zero || !SetThreadDesktop(desktop)){
            Console.WriteLine("Desktop error: "+Marshal.GetLastWin32Error());return false;
        }
        return true;
    }
    [STAThread]
    static int Main(){
        bool hosted=Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true" &&
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")=="github-hosted" &&
            Environment.GetEnvironmentVariable("OMNICOPY_DISPOSABLE_CLIPBOARD")=="yes";
        bool isolated=hosted || Isolate();
        string cache=Path.Combine(Path.GetTempPath(),"omni-tests-"+Guid.NewGuid().ToString("N"));
        try{
            if(Environment.GetEnvironmentVariable("OMNICOPY_TEST_RENDER")=="yes"){
                Application.EnableVisualStyles();
                using(var form=new Setup())
                using(var surface=new Panel{Size=form.ClientSize,BackColor=form.BackColor,Font=form.Font}){
                    surface.Controls.AddRange(form.Controls.Cast<Control>().ToArray());
                    surface.CreateControl();
                    using(var bitmap=new Bitmap(surface.Width,surface.Height)){
                        surface.DrawToBitmap(bitmap,new Rectangle(0,0,surface.Width,surface.Height));
                        bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"setup.png"),ImageFormat.Png);
                    }
                }
            }
            if(hosted){
                string executable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"OmniCopy.exe");
                Setup.InstallFrom(executable);
                Assert(File.Exists(Program.Installed)&&File.Exists(Path.Combine(Program.Addon,"manifest.json")),"Native packaged install");
                foreach(string browser in Program.Browsers)
                    using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Setup.RegistryPath(browser)))
                        Assert(key!=null&&File.Exists((string)key.GetValue("")),"Registered "+browser);
                Setup.Unregister();
                foreach(string browser in Program.Browsers)
                    using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Setup.RegistryPath(browser)))
                        Assert(key==null,"Unregistered "+browser);
                Setup.InstallFrom(executable);
            }
            if(Environment.GetEnvironmentVariable("OMNICOPY_TEST_OCR")=="yes"){
                using(var sampleImage=new Bitmap(800,145))
                using(var pen=Graphics.FromImage(sampleImage))
                using(var encoded=new MemoryStream())
                using(var typeface=new Font("Microsoft YaHei UI",28)){
                    pen.Clear(Color.White);
                    pen.DrawString("OmniCopy 2026",typeface,Brushes.Black,12,4);
                    pen.DrawString("测试文字识别",typeface,Brushes.Black,12,64);
                    sampleImage.Save(encoded,ImageFormat.Png);
                    var task=System.Threading.Tasks.Task.Run(()=>Recognition.Read(encoded.ToArray(),"zh"));
                    if(!task.Wait(TimeSpan.FromSeconds(10)))throw new TimeoutException();
                    Console.WriteLine("Recognized: "+task.Result);
                    Assert(task.Result.Contains("2026"),"OCR digits");
                    Assert(task.Result.Contains("文字识别"),"OCR Chinese");
                }
            }
            string unpack=Path.Combine(cache,"test extension");
            Assert(Program.Unpack(unpack)==11 && File.Exists(Path.Combine(unpack,"icons","48.png")) &&
                File.ReadAllText(Path.Combine(unpack,"manifest.json")).Contains("OmniCopy"),"Embedded extension extraction");
            Assert(Routing.Choose("EXCEL","")==Kind.Sheet && Routing.Choose("et","")==Kind.Sheet,"Excel and WPS");
            Assert(Routing.Choose("explorer","CabinetWClass")==Kind.Files && Routing.Choose("explorer","Shell_TrayWnd")==Kind.Picture,"Explorer and taskbar");
            Assert(Routing.Choose("Weixin","")==Kind.Picture && Routing.Choose("notepad","")==Kind.Text,"Chat and text");
            Assert(Routing.Cell("\t=42")=="'=42" && Routing.Cell("-2.05")=="-2.05","Spreadsheet safety");
            var sample=new byte[]{3,0,0,0,7,8,9};
            Assert(NativeSession.ReadFrame(new MemoryStream(sample)).SequenceEqual(new byte[]{7,8,9}),"Native framing");
            bool rejected=false;
            try{NativeSession.ReadFrame(new MemoryStream(new byte[]{255,255,255,127}));}catch(InvalidDataException){rejected=true;}
            Assert(rejected,"Oversized frame rejected");
            var data=new MemoryStream();
            using(var bitmap=new Bitmap(8,6)){bitmap.SetPixel(1,1,Color.Blue);bitmap.Save(data,ImageFormat.Png);}
            string url="data:image/png;base64,"+Convert.ToBase64String(data.ToArray());
            var payload=new Packet{id=1,shot=url,text="你好 👋",images=new[]{url,url},rows=new[]{new[]{"书名","价格"},new[]{"蓝色","8"}}};
            string json=Program.Json().Serialize(payload);
            using(var s=new Selection(Program.Json().Deserialize<Packet>(json),cache)){
                uint fmt;
                var bits=Clip.Pack(s,Kind.Picture,out fmt);
                Assert(fmt==8&&BitConverter.ToInt32(bits,4)==8,"CF_DIB width");
                var files=Clip.Pack(s,Kind.Files,out fmt);
                Assert(fmt==15 && files[16]==1 && File.Exists(s.Files[0]) && Encoding.Unicode.GetString(files,20,files.Length-20).EndsWith("\0\0",StringComparison.Ordinal),"Unicode file drop");
                Assert(s.Sheet=="书名\t价格\r\n蓝色\t8","TSV delimiters");
                if(isolated)LiveClipboard(s);
                else Console.WriteLine("SKIP - private station unavailable. No clipboard access.");
            }
            payload.images=new string[0];
            using(var s=new Selection(payload,cache)){Assert(s.Files.Count==1,"Picture fallback");}
            payload.shot="bad";rejected=false;
            try{using(var s=new Selection(payload,cache)){} }catch(InvalidDataException){rejected=true;}
            Assert(rejected,"Bad image rejected");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{
            if(Directory.Exists(cache) && Path.GetFileName(cache).StartsWith("omni-tests-") && Path.GetDirectoryName(Path.GetFullPath(cache))==Path.GetTempPath().TrimEnd('\\'))
                Directory.Delete(cache,true);
        }
    }
    static void LiveClipboard(Selection s){
        using(var ui=new Control()){
            uint seq=Clip.Put(ui.Handle,s,Kind.Sheet,null);
            Assert(seq!=0 && Clipboard.GetText()==s.Sheet,"Isolated clipboard: Unicode table");
            seq=Clip.Put(ui.Handle,s,Kind.Files,seq);
            Console.WriteLine("File sequence={0} now={1}, paths={2}",seq,Clip.GetClipboardSequenceNumber(),Clipboard.GetFileDropList().Count);
            Assert(seq!=0 && Clipboard.GetFileDropList().Count==2,"Isolated clipboard: file list");
            seq=Clip.Put(ui.Handle,s,Kind.Picture,seq);
            using(var picture=Clipboard.GetImage()){Assert(seq!=0 && picture!=null && picture.Height==6,"Isolated clipboard: real bitmap");}
            seq=Clip.Put(ui.Handle,s,Kind.Text,seq);
            Assert(seq!=0 && Clipboard.GetText()==s.Plain,"Isolated clipboard: plain text");
            Clipboard.SetText("new content");
            Assert(Clip.Put(ui.Handle,s,Kind.Sheet,seq)==0 && Clipboard.GetText()=="new content","External clipboard changes win");
        }
    }
}
