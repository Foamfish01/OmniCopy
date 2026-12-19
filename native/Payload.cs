using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Specialized;

namespace OmniCopy {
    public sealed class Packet {
        public int id { get; set; }
        public bool ping { get; set; }
        public string ocr { get; set; }
        public string shot { get; set; }
        public string[][] rows { get; set; }
        public string text { get; set; }
        public string[] images { get; set; }
        public string[] names { get; set; }
    }
    internal enum Kind {
        Picture,
        Sheet,
        Text,
        Files
    }
    internal static class Routing {
        internal static Kind Choose(string process, string windowClass) {
            switch ((process ?? "").ToLowerInvariant()) {
            case "excel":
            case "et":
            case "scalc":
                return Kind.Sheet;
            case "soffice.bin":
                if (windowClass == "SALFRAME")
                    return Kind.Sheet;
                break;
            case "explorer":
                if (windowClass == "CabinetWClass" || windowClass == "ExploreWClass" ||
                    windowClass == "WorkerW" || windowClass == "Progman")
                    return Kind.Files;
                break;
            case "notepad":
            case "notepad++":
            case "code":
            case "sublime_text":
            case "winword":
            case "wps":
            case "typora":
            case "obsidian":
                return Kind.Text;
            }
            return Kind.Picture;
        }
        internal static string Cell(string value) {
            string s = (value ?? "")
                           .Replace('\r', ' ')
                           .Replace('\n', ' ')
                           .Replace('\t', ' ')
                           .Replace('\0', ' ')
                           .Trim();
            if (s.Length > 0 && "=+-@＝＋－＠".IndexOf(s[0]) != -1 &&
                !System.Text.RegularExpressions.Regex.IsMatch(s, @"^-\d+(\.\d+)?$"))
                return "'" + s;
            return s;
        }
    }
    internal sealed class Selection {
        internal readonly byte[] Dib;
        internal readonly string Plain, Sheet;
        internal readonly StringCollection Files = new StringCollection();
        internal static byte[] Decode(string url, ref long pixels) {
            const string prefix = "data:image/png;base64,";
            if (url == null || !url.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException();
            byte[] bytes = Convert.FromBase64String(url.Substring(prefix.Length));
            if (bytes.Length < 33 || BitConverter.ToUInt64(bytes, 0) != 0x0a1a0a0d474e5089UL ||
                Encoding.ASCII.GetString(bytes, 12, 4) != "IHDR")
                throw new InvalidDataException();
            int w = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 16));
            int h = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 20));
            if (w < 1 || h < 1 || w > 8192 || h > 8192 || (pixels += (long)w * h) > 20000000)
                throw new InvalidDataException();
            return bytes;
        }
        internal Selection(Packet p, string cache) {
            if (p == null || p.images == null || p.images.Length > 36 || p.rows == null || p.rows.Length > 1600)
                throw new InvalidDataException();
            Sheet = string.Join("\r\n", p.rows.Select(row => string.Join("\t", row.Select(Routing.Cell))));
            Plain = string.IsNullOrWhiteSpace(p.text) ? Sheet : p.text.Replace("\0", "");
            long pixels = 0;
            var png = Decode(p.shot, ref pixels);
            Dib = ToDib(png);
            var files =
                p.images.Length == 0 ? new[] { png } : p.images.Select(s => Decode(s, ref pixels)).ToArray();
            string folder = Path.Combine(cache, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            for (int i = 0; i < files.Length; i++) {
                string label = p.names != null && i < p.names.Length ? p.names[i] : null;
                if (string.IsNullOrEmpty(label) || !System.Text.RegularExpressions.Regex.IsMatch(
                                                       label, @"^\d{2}-[\p{L}\p{N} _-]{1,48}\.png\z"))
                    label = string.Format("{0:D2}.png", i + 1);
                string file = Path.Combine(folder, "OmniCopy-" + stamp + "-" + label);
                if (file.Length >= 255 || Files.Contains(file))
                    file = Path.Combine(folder, string.Format("OmniCopy-{0:D2}.png", i + 1));
                File.WriteAllBytes(file, files[i]);
                Files.Add(file);
            }
        }
        // Build the clipboard DIB once on the native message reader thread. Subsequent
        // foreground switches only copy this byte array into Windows-owned memory.
        static byte[] ToDib(byte[] png) {
            using (var input = new MemoryStream(png)) using (
                var source = Image.FromStream(
                    input, true,
                    true)) using (var bitmap =
                                      new Bitmap(
                                          source.Width, source.Height,
                                          PixelFormat.Format24bppRgb)) using (var data =
                                                                                  new MemoryStream(
                                                                                      54 +
                                                                                      ((source.Width * 3 + 3) &
                                                                                       ~3) *
                                                                                          source.Height)) {
                using (var g = Graphics.FromImage(bitmap)) {
                    g.Clear(Color.White);
                    g.DrawImageUnscaled(source, 0, 0);
                }
                bitmap.Save(data, ImageFormat.Bmp);
                var dib = new byte[data.Length - 14];
                Buffer.BlockCopy(data.GetBuffer(), 14, dib, 0, dib.Length);
                return dib;
            }
        }
    }
}
