using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

internal enum CaptureSource { Area, PointerScreen, ForegroundWindow }

internal sealed class CapturePreferences
{
    internal uint Modifiers = 3;
    internal uint Key = (uint)Keys.F6;
    internal CaptureSource Source = CaptureSource.PointerScreen;
    internal int Opacity = 85;
    internal Rectangle Bounds = Rectangle.Empty;
    internal Rectangle Area = Rectangle.Empty;

    internal CapturePreferences Copy()
    {
        return new CapturePreferences { Modifiers = Modifiers, Key = Key, Source = Source,
            Opacity = Opacity, Bounds = Bounds, Area = Area };
    }
    internal static string DefaultPath
    {
        get {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (String.IsNullOrEmpty(root)) throw new IOException("Yerel ayar klasörü bulunamadı.");
            return Path.Combine(root, "Ustte", "capture-v1.txt");
        }
    }
    internal static bool ValidHotkey(uint modifiers, uint key)
    {
        if (modifiers == 0 || (modifiers & ~7U) != 0) return false;
        bool supported = key == 0x20 || (key >= 0x30 && key <= 0x39) || (key >= 0x41 && key <= 0x5A)
            || (key >= 0x70 && key <= 0x87 && key != 0x7B);
        if (!supported) return false;
        return !(modifiers == 3 && (key == 0x20 || (key >= 0x76 && key <= 0x7A)));
    }
    internal static string HotkeyText(uint modifiers, uint key)
    {
        return ((modifiers & 2) != 0 ? "Ctrl+" : "") + ((modifiers & 1) != 0 ? "Alt+" : "")
            + ((modifiers & 4) != 0 ? "Shift+" : "") + KeyText(key);
    }
    internal static string KeyText(uint key)
    {
        if (key == 0x20) return "Space";
        if (key >= 0x30 && key <= 0x39) return ((char)key).ToString();
        return ((Keys)key).ToString();
    }
    static bool ValidRectangle(Rectangle r, bool source)
    {
        if (r == Rectangle.Empty) return true;
        return Math.Abs((long)r.X) <= 131072 && Math.Abs((long)r.Y) <= 131072
            && r.Width >= 2 && r.Height >= 2 && r.Width <= 16384 && r.Height <= 16384
            && (!source || (long)r.Width * r.Height <= 16777216);
    }
    internal void Validate()
    {
        if (!ValidHotkey(Modifiers, Key))
            throw new ArgumentException("Ctrl, Alt veya Shift ile bir tuş seçin. F12 ve Üstte'nin mevcut kısayolları kullanılamaz.");
        if (!Enum.IsDefined(typeof(CaptureSource), Source) || Opacity < 20 || Opacity > 100
            || !ValidRectangle(Bounds, false) || !ValidRectangle(Area, true))
            throw new ArgumentException("Görüntü ayarlarının değerleri geçersiz.");
    }
    static int Number(string text)
    { return Int32.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture); }
    static Rectangle ReadRectangle(string text)
    {
        string[] pieces = text.Split(',');
        if (pieces.Length != 4) throw new FormatException();
        return new Rectangle(Number(pieces[0]), Number(pieces[1]), Number(pieces[2]), Number(pieces[3]));
    }
    static string WriteRectangle(Rectangle r)
    {
        return String.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", r.X, r.Y, r.Width, r.Height);
    }
    internal static CapturePreferences Load(string path, out string warning)
    {
        warning = null;
        try {
            if (!File.Exists(path)) return new CapturePreferences();
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException();
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8)) {
                int split = line.IndexOf('=');
                if (split <= 0) throw new FormatException();
                values.Add(line.Substring(0, split), line.Substring(split + 1));
            }
            if (values.Count != 7 || (values["version"] != "1" && values["version"] != "2"))
                throw new InvalidDataException();
            CapturePreferences result = new CapturePreferences {
                Modifiers = checked((uint)Number(values["modifiers"])),
                Key = checked((uint)Number(values["key"])),
                Source = (CaptureSource)Number(values["source"]),
                Opacity = Number(values["opacity"]),
                Bounds = ReadRectangle(values["bounds"]), Area = ReadRectangle(values["area"])
            };
            result.Validate();
            // Revision 2 replaces only the old placement; the file path stays unchanged.
            if (values["version"] == "1") result.Bounds = Rectangle.Empty;
            return result;
        }
        catch (Exception) {
            warning = "Kayıtlı görüntü ayarları okunamadı; varsayılanlar kullanılıyor.";
            return new CapturePreferences();
        }
    }
    internal string Save(string path)
    {
        string temporary = null;
        try {
            Validate();
            if (String.IsNullOrEmpty(path)) throw new IOException();
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string[] lines = {
                "version=2", "modifiers=" + Modifiers.ToString(CultureInfo.InvariantCulture),
                "key=" + Key.ToString(CultureInfo.InvariantCulture),
                "source=" + ((int)Source).ToString(CultureInfo.InvariantCulture),
                "opacity=" + Opacity.ToString(CultureInfo.InvariantCulture),
                "bounds=" + WriteRectangle(Bounds), "area=" + WriteRectangle(Area)
            };
            File.WriteAllLines(temporary, lines, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            temporary = null;
            return null;
        }
        catch (Exception) { return "Ayarlar bu oturum için uygulandı; diske kaydedilemedi."; }
        finally {
            if (temporary != null) {
                try { File.Delete(temporary); }
                catch (Exception) { }
            }
        }
    }
}
