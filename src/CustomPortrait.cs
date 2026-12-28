using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TempTray
{
    // User-selected artwork is a private local, normalized PNG. No original file
    // name, source path or image metadata is retained, and the file is never bundled.
    internal static class CustomPortrait
    {
        private const int MaxBytes = 16 * 1024 * 1024;
        private const int MaxDimension = 4096;
        private static readonly object Sync = new object();
        private static DateTime _stamp;
        private static long _size;
        private static BitmapSource _cached;
        private static string LocalPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TempTray", "panel-portrait.png"); }
        }

        internal static bool HasSavedImage { get { return File.Exists(LocalPath); } }
        internal static BitmapSource Current()
        {
            lock (Sync)
            {
                try
                {
                    var file = new FileInfo(LocalPath);
                    if (!file.Exists) { _cached = null; return null; }
                    if (_cached != null && file.LastWriteTimeUtc == _stamp && file.Length == _size) return _cached;
                    _stamp = file.LastWriteTimeUtc;
                    _size = file.Length;
                    _cached = Load(LocalPath);
                }
                catch { _cached = null; }
                return _cached;
            }
        }
        private static bool IsLocal(string path)
        {
            string full = Path.GetFullPath(path);
            if (full.StartsWith("\\\\", StringComparison.Ordinal)) return false;
            var drive = new DriveInfo(Path.GetPathRoot(full));
            if (drive.DriveType == DriveType.Network || drive.DriveType == DriveType.NoRootDirectory) return false;
            // TempTray can run elevated for sensor access. Do not follow user-supplied
            // reparse points, network redirections or offline/cloud placeholders.
            string item=full;
            while (!string.IsNullOrEmpty(item))
            {
                try
                {
                    if ((File.GetAttributes(item) & (FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0) return false;
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                string parent=Path.GetDirectoryName(item);
                if(parent==item) break;
                item=parent;
            }
            return true;
        }

        private static int Big16(byte[] b, int i) { return b[i] << 8 | b[i+1]; }
        private static long Big32(byte[] b, int i) { return (long)b[i] << 24 | (long)b[i+1] << 16 | (long)b[i+2] << 8 | b[i+3]; }
        private static long Little32(byte[] b, int i) { return (long)b[i] | (long)b[i+1] << 8 | (long)b[i+2] << 16 | (long)b[i+3] << 24; }
        private static int Little24(byte[] b, int i) { return b[i] | b[i+1] << 8 | b[i+2] << 16; }
        private static bool Tag(byte[] b, int i, string s)
        {
            if (i < 0 || i > b.Length - s.Length) return false;
            for (int j = 0; j < s.Length; j++) if (b[i+j] != s[j]) return false;
            return true;
        }

        // Inspect dimensions BEFORE loading through a WIC decoder. Limit compressed
        // bytes and decoded dimensions, and do not accept arbitrary WIC formats.
        private static bool Header(byte[] b, out int w, out int h)
        {
            w = h = 0;
            long width = 0, height = 0;
            if (b.Length >= 33 && b[0] == 137 && Tag(b,1,"PNG") && b[4]==13 && b[5]==10 &&
                b[6]==26 && b[7]==10 && Big32(b,8)==13 && Tag(b,12,"IHDR"))
            {
                width = Big32(b,16); height = Big32(b,20);
            }
            else if (b.Length >= 4 && b[0] == 255 && b[1] == 216)
            {
                int i = 2;
                while (i < b.Length - 3)
                {
                    if (b[i++] != 255) return false;
                    while (i < b.Length && b[i] == 255) i++;
                    if (i >= b.Length) return false;
                    int marker = b[i++];
                    if (marker == 0xd9 || marker == 0xda || marker == 0 || i+2>b.Length) return false;
                    if (marker == 1 || (marker >= 0xd0 && marker <= 0xd7)) continue;
                    int length = Big16(b,i);
                    if (length < 2 || length > b.Length-i) return false;
                    if ((marker >= 0xc0 && marker <= 0xcf) && marker != 0xc4 && marker != 0xc8 && marker != 0xcc)
                    {
                        if(length < 8) return false;
                        height = Big16(b,i+3); width = Big16(b,i+5);
                        break;
                    }
                    i += length;
                }
            }
            else if (b.Length >= 25 && Tag(b,0,"RIFF") && Tag(b,8,"WEBP") && Little32(b,4)+8==b.Length)
            {
                long canvasW=0,canvasH=0;
                int offset=12;
                while(offset<b.Length)
                {
                    if(offset>b.Length-8) return false;
                    long len=Little32(b,offset+4);
                    int p=offset+8;
                    long next=p+len+(len&1);
                    if(next>b.Length) return false;
                    if(Tag(b,offset,"ANIM") || Tag(b,offset,"ANMF")) return false;
                    if(Tag(b,offset,"VP8X"))
                    {
                        if(offset!=12 || len!=10 || (b[p]&2)!=0) return false;
                        canvasW=1+Little24(b,p+4); canvasH=1+Little24(b,p+7);
                    }
                    else if(Tag(b,offset,"VP8L"))
                    {
                        if(width!=0 || len<5 || b[p]!=0x2f) return false;
                        long bits=Little32(b,p+1);
                        width=1+(bits&0x3fff); height=1+((bits>>14)&0x3fff);
                    }
                    else if(Tag(b,offset,"VP8 "))
                    {
                        if(width!=0 || len<10 || b[p+3]!=0x9d || b[p+4]!=1 || b[p+5]!=0x2a) return false;
                        width=(b[p+6]|b[p+7]<<8)&0x3fff; height=(b[p+8]|b[p+9]<<8)&0x3fff;
                    }
                    offset=(int)next;
                }
                if(canvasW!=0 && (width!=canvasW || height!=canvasH)) return false;
            }
            if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension) return false;
            w=(int)width; h=(int)height; return true;
        }

        internal static BitmapSource Load(string path)
        {
            try
            {
                if (!IsLocal(path)) return null;
                byte[] data;
                using (var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                {
                    if (file.Length < 4 || file.Length > MaxBytes) return null;
                    data = new byte[(int)file.Length];
                    for (int pos=0; pos<data.Length;)
                    {
                        int read=file.Read(data,pos,data.Length-pos);
                        if(read<=0) return null;
                        pos+=read;
                    }
                    if(file.ReadByte()!=-1) return null;
                }
                int w,h;
                if (!Header(data,out w,out h)) return null;
                using (var stream = new MemoryStream(data,false))
                {
                    BitmapFrame frame=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
                    if (frame.PixelWidth!=w || frame.PixelHeight!=h) return null;
                    int edge=Math.Min(w,h);
                    BitmapSource crop=new CroppedBitmap(frame,new Int32Rect((w-edge)/2,(h-edge)/2,edge,edge));
                    if(edge>256) crop=new TransformedBitmap(crop,new ScaleTransform(256.0/edge,256.0/edge));
                    var pixels=new FormatConvertedBitmap(crop,PixelFormats.Bgra32,null,0);
                    int stride=pixels.PixelWidth*4;
                    var raw=new byte[stride*pixels.PixelHeight];
                    pixels.CopyPixels(raw,stride,0);
                    // Copy only pixels to a fresh bitmap: strips EXIF, comments, location,
                    // file names and other metadata before local storage.
                    BitmapSource clean=BitmapSource.Create(pixels.PixelWidth,pixels.PixelHeight,96,96,PixelFormats.Bgra32,null,raw,stride);
                    clean.Freeze(); return clean;
                }
            }
            catch { return null; }
        }

        internal static bool Import(string source,string destination)
        {
            BitmapSource image=Load(source);
            if(image==null) return false;
            string temp=null;
            try
            {
                if(!IsLocal(destination)) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                if(!IsLocal(destination)) return false;
                temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image)); encoder.Save(file);
                }
                if(File.Exists(destination)) File.Replace(temp,destination,null);
                else File.Move(temp,destination);
                return true;
            }
            catch { return false; }
            finally { if(temp!=null) try { File.Delete(temp); } catch { } }
        }

        internal static bool Clear(string path)
        {
            try { if(!IsLocal(path)) return false; File.Delete(path); return true; } catch(DirectoryNotFoundException) { return true; } catch { return false; }
        }

        internal static bool Choose(Window owner)
        {
            var dialog=new Microsoft.Win32.OpenFileDialog
            {
                Title=Loc.T("Картинка панели","Panel image","Зображення панелі"),
                Filter=Loc.T("Изображения","Images","Зображення")+" (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp",
                CheckFileExists=true,Multiselect=false, RestoreDirectory=true
            };
            if(dialog.ShowDialog(owner)!=true) return false;
            lock(Sync)
            {
                if(Import(dialog.FileName,LocalPath)) { _cached=null; return true; }
            }
            MessageBox.Show(owner,Loc.T("Не удалось сохранить картинку. Выберите локальный PNG, JPEG или поддерживаемый WebP до 16 МБ и 4096 × 4096 пикселей.",
                "Could not save the image. Choose a local PNG, JPEG or supported WebP up to 16 MB and 4096 × 4096 pixels.",
                "Не вдалося зберегти зображення. Виберіть локальний PNG, JPEG або підтримуваний WebP до 16 МБ і 4096 × 4096 пікселів."),
                "TempTray",MessageBoxButton.OK,MessageBoxImage.Warning);
            return false;
        }

        internal static bool Reset(Window owner)
        {
            lock(Sync) { if(Clear(LocalPath)) { _cached=null; return true; } }
            MessageBox.Show(owner,Loc.T("Не удалось сбросить картинку.","Could not reset the image.","Не вдалося скинути зображення."),
                "TempTray",MessageBoxButton.OK,MessageBoxImage.Warning);
            return false;
        }
    }

}
