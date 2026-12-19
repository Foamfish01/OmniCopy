using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Linq;

namespace OmniCopy {
    internal static class Clip {
        [DllImport("user32.dll")]
        static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")]
        static extern bool CloseClipboard();
        [DllImport("user32.dll")]
        static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")]
        static extern bool EmptyClipboard();
        [DllImport("user32.dll")]
        internal static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll")]
        static extern IntPtr SetClipboardData(uint format, IntPtr handle);
        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")]
        static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalFree(IntPtr handle);

        internal static byte[] Pack(Selection selection, Kind kind, out uint format) {
            string value = kind == Kind.Sheet ? selection.Sheet : selection.Plain;
            if (kind == Kind.Files) {
                format = 15; // CF_HDROP with a Unicode DROPFILES header
                var paths =
                    Encoding.Unicode.GetBytes(string.Join("\0", selection.Files.Cast<string>()) + "\0\0");
                var raw = new byte[20 + paths.Length];
                raw[0] = 20;
                raw[16] = 1;
                paths.CopyTo(raw, 20);
                return raw;
            }
            if ((kind == Kind.Sheet || kind == Kind.Text) && value.Length > 0) {
                format = 13;
                return Encoding.Unicode.GetBytes(value + "\0");
            }
            format = 8; // CF_DIB, no BMP file header
            return selection.Dib;
        }
        // Validate the sequence while holding the clipboard. A new copy always wins.
        internal static uint Put(IntPtr owner, Selection selection, Kind kind, uint? expected) {
            uint format;
            byte[] bytes = Pack(selection, kind, out format);
            IntPtr mem = GlobalAlloc(2, (UIntPtr)bytes.Length);
            if (mem == IntPtr.Zero)
                throw new OutOfMemoryException();
            try {
                var ptr = GlobalLock(mem);
                if (ptr == IntPtr.Zero)
                    throw new OutOfMemoryException();
                try {
                    Marshal.Copy(bytes, 0, ptr, bytes.Length);
                } finally {
                    GlobalUnlock(mem);
                }
                if (!OpenClipboard(owner))
                    throw new IOException("剪贴板正忙。");
                try {
                    if (expected.HasValue &&
                        (expected.Value != GetClipboardSequenceNumber() || GetClipboardOwner() != owner))
                        return 0;
                    if (!EmptyClipboard() || SetClipboardData(format, mem) == IntPtr.Zero)
                        throw new IOException("写入剪贴板失败。");
                    mem = IntPtr.Zero;
                    // Rapid application switching should not fill Windows clipboard history.
                    uint exclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
                    if (exclude != 0) {
                        var marker = GlobalAlloc(0x42, (UIntPtr)4);
                        if (marker != IntPtr.Zero && SetClipboardData(exclude, marker) == IntPtr.Zero)
                            GlobalFree(marker);
                    }
                } finally {
                    CloseClipboard();
                }
                // Closing a text clipboard may add CF_LOCALE and advance the sequence.
                uint seq = GetClipboardSequenceNumber();
                return GetClipboardOwner() == owner ? seq : 0;
            } finally {
                if (mem != IntPtr.Zero)
                    GlobalFree(mem);
            }
        }
    }
    internal sealed class NativeSession : ApplicationContext {
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr h, StringBuilder buffer, int count);
        readonly int ownPid = Process.GetCurrentProcess().Id;
        readonly Stream input, output;
        readonly Control ui = new Control();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        // Observe foreground changes only for a live Smart Paste session. The slower
        // timer checks for clipboard replacement or timeout, and retries busy writes.
        const uint Foreground = 3;
        delegate void WindowEvent(IntPtr hook, uint kind, IntPtr window, int obj, int child, uint thread,
                                  uint time);
        [DllImport("user32.dll")]
        static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, WindowEvent callback, uint pid,
                                             uint thread, uint flags);
        [DllImport("user32.dll")]
        static extern bool UnhookWinEvent(IntPtr hook);
        readonly WindowEvent windowEvent;
        IntPtr foregroundHook;
        bool queued;
        Selection selection;
        uint sequence;
        IntPtr last;
        Kind current;
        DateTime until;
        internal NativeSession(Stream source, Stream sink) {
            input = source;
            output = sink;
            var handle = ui.Handle;
            tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var menu = new ContextMenuStrip();
            menu.Items.Add("结束智能粘贴", null, (s, e) => ExitThread());
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => ExitThread();
            windowEvent = (hook, kind, window, obj, child, thread, time) => {
                if (queued || window == last || ui.IsDisposed)
                    return;
                queued = true;
                ui.BeginInvoke(new Action(() => {
                    queued = false;
                    if (!ui.IsDisposed)
                        Tick(null, EventArgs.Empty);
                }));
            };
            timer.Tick += Tick;
            until = DateTime.UtcNow.AddMinutes(1);
            timer.Start();
            ThreadPool.QueueUserWorkItem(Read);
        }
        internal static byte[] ReadFrame(Stream stream) {
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true)) {
                int size = reader.ReadInt32();
                if (size <= 0 || size > 32 * 1024 * 1024)
                    throw new InvalidDataException();
                var bytes = reader.ReadBytes(size);
                if (bytes.Length != size)
                    throw new EndOfStreamException();
                return bytes;
            }
        }
        void Reply(int id, bool ok, string error, Reading reading = null) {
            var bytes = Encoding.UTF8.GetBytes(Program.Json().Serialize(
                new { id = id, ok = ok, error = error, text = reading == null ? null : reading.Text,
                      rows = reading == null ? null : reading.Rows }));
            using (var writer = new BinaryWriter(output, Encoding.UTF8, true)) {
                writer.Write(bytes.Length);
                writer.Write(bytes);
                writer.Flush();
            }
        }
        void Read(object unused) {
            try {
                while (true) {
                    var packet = Program.Json().Deserialize<Packet>(Encoding.UTF8.GetString(ReadFrame(input)));
                    if (packet == null)
                        break;
                    if (packet.ping) {
                        Reply(packet.id, true, "");
                        continue;
                    }
                    if (packet.ocr != null) {
                        try {
                            long size = 0;
                            var png = Selection.Decode(packet.shot, ref size);
                            var result = Recognition.Analyze(png, packet.ocr);
                            Reply(packet.id, true, "", result);
                        } catch (NotSupportedException ex) {
                            Reply(packet.id, false, ex.Message);
                        } catch (Exception) {
                            Reply(packet.id, false, "本机文字识别不可用，请检查 Windows 语言组件或缩小范围。");
                        }
                        continue;
                    }
                    try {
                        Program.CleanCache(false);
                        var next = new Selection(packet, Program.Cache);
                        ui.Invoke(new Action(() => Activate(next)));
                        Reply(packet.id, true, "");
                    } catch (Exception) {
                        Reply(packet.id, false, "无法处理本次选区。请缩小范围并检查剪贴板是否被其他软件占用。");
                    }
                }
            } catch (Exception) {
            } finally {
                try {
                    ui.BeginInvoke(new Action(ExitThread));
                } catch (InvalidOperationException) {
                }
            }
        }
        void Activate(Selection next) {
            uint seq = Clip.Put(ui.Handle, next, Kind.Picture, null);
            if (seq == 0)
                throw new IOException("剪贴板已更新。");
            selection = next;
            sequence = seq;
            current = Kind.Picture;
            last = IntPtr.Zero;
            until = DateTime.UtcNow.AddMinutes(10);
            tray.Text = "OmniCopy · 截图 · 双击结束";
            tray.Visible = true;
            if (foregroundHook == IntPtr.Zero)
                foregroundHook = SetWinEventHook(Foreground, Foreground, IntPtr.Zero, windowEvent, 0, 0, 0);
            timer.Interval = foregroundHook == IntPtr.Zero ? 90 : 600;
            Tick(null, EventArgs.Empty);
        }
        void Tick(object sender, EventArgs args) {
            if (DateTime.UtcNow >= until) {
                ExitThread();
                return;
            }
            if (selection == null)
                return;
            if (sequence == 0 || Clip.GetClipboardSequenceNumber() != sequence) {
                ExitThread();
                return;
            }
            IntPtr w = GetForegroundWindow();
            if (w == IntPtr.Zero || w == last)
                return;
            try {
                int pid;
                GetWindowThreadProcessId(w, out pid);
                var cls = new StringBuilder(256);
                GetClassName(w, cls, cls.Capacity);
                string process;
                using (var p = Process.GetProcessById(pid)) process = p.ProcessName;
                if (pid == ownPid || cls.ToString() == "Shell_TrayWnd")
                    return;
                Kind next = Routing.Choose(process, cls.ToString());
                if (next != current) {
                    uint seq = Clip.Put(ui.Handle, selection, next, sequence);
                    if (seq == 0) {
                        ExitThread();
                        return;
                    }
                    sequence = seq;
                    current = next;
                    string[] names = { "截图", "表格", "文字", "图片文件" };
                    tray.Text = "OmniCopy · " + names[(int)current] + " · 双击结束";
                }
                last = w;
            } catch (ArgumentException) {
            } catch (InvalidOperationException) {
            } catch (System.ComponentModel.Win32Exception) {
            } catch (IOException) {
            }
        }
        protected override void ExitThreadCore() {
            if (foregroundHook != IntPtr.Zero)
                UnhookWinEvent(foregroundHook);
            timer.Stop();
            timer.Dispose();
            tray.Visible = false;
            tray.Dispose();
            ui.Dispose();
            base.ExitThreadCore();
        }
    }
}
