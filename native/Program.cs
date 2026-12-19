using System;
using System.Text;
using System.IO;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace OmniCopy {
    internal static class Program {
        internal const string Origin = "chrome-extension://hhjeheiehpnodliafmmfbofncibgbmgc/";
        internal const string Host = "io.github.foamfish01.omnicopy";
        internal static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniCopy");
        internal static readonly string Cache = Path.Combine(Home, "Cache");
        internal static string Installed { get { return Path.Combine(Home, "OmniCopy.exe"); } }
        internal static readonly string[] Browsers = { @"Google\Chrome", @"Microsoft\Edge", "Chromium" };
        internal static JavaScriptSerializer Json() {
            return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 12 };
        }
        [STAThread]
        static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(args.Length>0 && args[0]==Origin) {
                using(var app=new NativeSession(Console.OpenStandardInput(), Console.OpenStandardOutput())){
                    Application.Run(app);
                }
                return 0;
            }
            if(args.Length!=0)return 2;
            Application.Run(new Setup());
            return 0;
        }
        internal static string Manifest(string path) {
            return Json().Serialize(new {
                name=Host, description="OmniCopy smart paste", path=path,
                type="stdio",allowed_origins=new[]{Origin}
            });
        }
        internal static void CleanCache(bool all) {
            if(!Directory.Exists(Cache))return;
            foreach(var d in Directory.GetDirectories(Cache)){
                Guid ignored;
                if(!Guid.TryParseExact(Path.GetFileName(d),"N",out ignored))continue;
                try {
                    if((File.GetAttributes(d)&FileAttributes.ReparsePoint)!=0)continue;
                    if(!all && Directory.GetLastWriteTimeUtc(d)>DateTime.UtcNow.AddDays(-1))continue;
                    foreach(var f in Directory.GetFiles(d,"OmniCopy-*.png"))File.Delete(f);
                    if(Directory.GetFileSystemEntries(d).Length==0)Directory.Delete(d);
                } catch(IOException){} catch(UnauthorizedAccessException){}
            }
        }
    }
    internal class Setup : Form {
        readonly string config=Path.Combine(Program.Home,Program.Host+".json");
        readonly Label status;
        readonly string source=Application.ExecutablePath;
        string RegistryPath(string browser){return @"Software\"+browser+@"\NativeMessagingHosts\"+Program.Host;}
        public Setup(){
            Text="OmniCopy  |  Windows 助手";
            AutoScaleMode=AutoScaleMode.Dpi;
            Font=new Font("Microsoft YaHei UI",10);
            BackColor=Color.White;
            Icon=Icon.ExtractAssociatedIcon(source);
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(538,365);
            var brand=new PictureBox{Image=Icon.ToBitmap(),Location=new Point(28,31),Size=new Size(36,36),SizeMode=PictureBoxSizeMode.Zoom};
            Controls.Add(brand);
            Controls.Add(new Label{Text="OmniCopy  万能框选",Location=new Point(76,28),Size=new Size(420,48),Font=new Font(Font.FontFamily,17,FontStyle.Bold)});
            Controls.Add(new Label{Text="安装后，框选网页并点击「智能粘贴」。切换到 Excel、微信或文件夹，按 Ctrl+V 粘贴。助手只在你发起会话时运行。",Location=new Point(28,88),Size=new Size(476,67)});
            Controls.Add(new Label{Text="只为当前用户注册 Chrome 与 Edge 通信组件，无需管理员权限。浏览器扩展需要手动加载。",Location=new Point(28,159),Size=new Size(476,61),ForeColor=Color.FromArgb(79,92,115)});
            status=new Label{Location=new Point(28,284),Size=new Size(480,72),Text=File.Exists(config)?"已安装。更新前请先在托盘结束智能粘贴。":"准备安装到 %LocalAppData%\\OmniCopy"};
            Controls.Add(status);
            ActionButton("安装 / 更新",28,145,Install,true);
            ActionButton("打开扩展目录",183,156,OpenExtension,false);
            ActionButton("卸载助手",349,154,Remove,false);
        }
        void ActionButton(string label,int x,int w,Action action,bool primary){
            var b=new Button{Text=label,Location=new Point(x,221),Size=new Size(w,43),FlatStyle=FlatStyle.Flat,
                BackColor=primary?Color.FromArgb(36,73,236):Color.FromArgb(239,242,249), ForeColor=primary?Color.White:Color.FromArgb(18,30,58)};
            b.FlatAppearance.BorderSize=0;
            b.Click+=(s,e)=>{try{action();}catch(Exception err){status.Text="操作未完成。"+err.Message;}};
            Controls.Add(b);
        }
        void Install(){
            Directory.CreateDirectory(Program.Home);
            if(!string.Equals(source,Program.Installed,StringComparison.OrdinalIgnoreCase))
                File.Copy(source,Program.Installed,true);
            File.WriteAllText(config,Program.Manifest(Program.Installed),new UTF8Encoding(false));
            foreach(var browser in Program.Browsers)
                using(var key=Registry.CurrentUser.CreateSubKey(RegistryPath(browser))) key.SetValue("",config);
            status.Text="安装完成。请保留解压目录，在扩展管理页启用开发人员模式，选择「加载解压缩的扩展」，选中 extension 文件夹。";
        }
        void OpenExtension(){
            string dir=Path.Combine(Path.GetDirectoryName(source),"extension");
            if(!File.Exists(Path.Combine(dir,"manifest.json")))throw new IOException("请在完整解压后的安装包中运行。");
            Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});
        }
        void Remove(){
            if(MessageBox.Show("将注销助手并清理它生成的临时图片。浏览器扩展请在扩展管理页移除。","卸载助手",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            foreach(var browser in Program.Browsers){
                string path=RegistryPath(browser);
                bool own;
                using(var key=Registry.CurrentUser.OpenSubKey(path))own=key!=null && (string)key.GetValue("")==config;
                if(own)Registry.CurrentUser.DeleteSubKey(path,false);
            }
            Program.CleanCache(true);
            File.Delete(config);
            if(!string.Equals(source,Program.Installed,StringComparison.OrdinalIgnoreCase)){
                File.Delete(Program.Installed);
                status.Text="已注销并卸载助手。请在浏览器中移除扩展。";
            }else status.Text="已注销。关闭窗口后可手动移除助手程序。";
        }
    }
}
