#if DECK_TESTS
using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace Deck
{
    internal static partial class Tests
    {
        static void FolderBadgeChecks()
        {
            string journal=Path.Combine(Store.Data,"快捷方式图标.bin");
            if(!LaunchScope.Isolated||!Store.Same(Store.Account,Store.Home)||File.Exists(journal))
                throw new IOException("Use an isolated test account with no active shortcut icon.");
            string root=Path.Combine(Store.Home,"图标测试-"+Guid.NewGuid().ToString("N"));
            string folder=Directory.CreateDirectory(Path.Combine(root,"快捷方式")).FullName;
            string ini=Path.Combine(folder,"desktop.ini"),icon=Path.Combine(folder,"SimpleDesk.StackPages.ico");
            string user=Path.Combine(folder,"保留.url");
            Store.Fresh(user,"original");
            const FileAttributes flags=FileAttributes.Hidden|FileAttributes.System;
            FolderBadge.Apply(folder);
            Check((File.GetAttributes(folder)&FileAttributes.ReadOnly)!=0&&(File.GetAttributes(ini)&flags)==flags&&
                (File.GetAttributes(icon)&flags)==flags&&File.Exists(journal)&&
                File.ReadAllText(ini)=="[.ShellClassInfo]\r\nIconResource=SimpleDesk.StackPages.ico,0\r\n",
                "folder icon uses a local relative resource with Explorer attributes");
            using(var stream=File.OpenRead(icon))
            {
                var frames=new IconBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames;
                Check(frames.Count==10&&frames.All(f=>f.PixelWidth==f.PixelHeight)&&frames.Any(f=>f.PixelWidth==256)&&
                    frames.Any(f=>f.PixelWidth==16),"Windows decodes the full multi-size icon including 256 px");
            }
            var snapshot=Fingerprint(folder);var record=File.ReadAllBytes(journal);
            FolderBadge.Apply(folder);FolderBadge.Undo(root);
            Check(snapshot==Fingerprint(folder)&&File.ReadAllBytes(journal).SequenceEqual(record),
                "repeated application and a different undo path cannot change the badge or recovery record");
            File.SetAttributes(folder,File.GetAttributes(folder)|FileAttributes.Hidden);
            using(var busy=File.Open(ini,FileMode.Open,FileAccess.Read,FileShare.Read))
                Reject(delegate{FolderBadge.Undo(folder);},"a busy helper keeps recovery pending");
            Check(File.Exists(journal)&&File.Exists(ini)&&File.Exists(icon),"a blocked undo keeps the original recovery data");
            FolderBadge.Undo(folder);FolderBadge.Undo(folder);
            Check(!File.Exists(journal)&&!File.Exists(ini)&&!File.Exists(icon)&&File.ReadAllText(user)=="original"&&
                (File.GetAttributes(folder)&(FileAttributes.ReadOnly|FileAttributes.Hidden))==FileAttributes.Hidden,
                "retry removes only the original helpers and the added read-only bit");
            File.SetAttributes(folder,FileAttributes.ReadOnly);
            FolderBadge.Apply(folder);FolderBadge.Undo(folder);
            Check((File.GetAttributes(folder)&FileAttributes.ReadOnly)!=0&&!File.Exists(ini)&&!File.Exists(icon),
                "an existing read-only flag survives undo");
            foreach(string file in new[]{ini,icon})
            {
                Store.Fresh(file,"user customization");snapshot=Fingerprint(folder);
                FolderBadge.Apply(folder);FolderBadge.Undo(folder);
                Check(snapshot==Fingerprint(folder)&&!File.Exists(journal),"existing "+Path.GetFileName(file)+" is never overwritten");
                File.Move(file,Path.Combine(root,Path.GetFileName(file)));
            }
            FolderBadge.Apply(folder);
            File.AppendAllText(ini,"; personal edit",System.Text.Encoding.Unicode);
            string original=Path.Combine(folder,"original.ico");
            File.Move(icon,original);File.Copy(original,icon);
            snapshot=Fingerprint(folder);
            FolderBadge.Undo(folder);
            Check(snapshot==Fingerprint(folder)&&!File.Exists(journal),
                "an in-place edit, a renamed helper and byte-identical replacement all survive undo");
            string english=Directory.CreateDirectory(Path.Combine(root,"Shortcuts")).FullName;
            FolderBadge.Apply(english);
            string moved=Path.Combine(root,"moved");
            Directory.Move(english,moved);Directory.CreateDirectory(english);
            Store.Fresh(Path.Combine(english,"desktop.ini"),"replacement");
            snapshot=Fingerprint(root);
            FolderBadge.Undo(english);
            Check(snapshot==Fingerprint(root)&&!File.Exists(journal)&&(File.GetAttributes(english)&FileAttributes.ReadOnly)==0,
                "a moved folder and a different folder at its old name both survive undo");
            string custom=Directory.CreateDirectory(Path.Combine(root,"Edited")).FullName;
            FolderBadge.Apply(custom);
            File.AppendAllText(Path.Combine(custom,"desktop.ini"),"; keep icon",System.Text.Encoding.Unicode);
            snapshot=Fingerprint(custom);FolderBadge.Undo(custom);
            Check(snapshot==Fingerprint(custom)&&(File.GetAttributes(custom)&FileAttributes.ReadOnly)!=0,
                "user changes to desktop.ini retain the original icon resource and folder flag");
        }
    }
}
#endif
