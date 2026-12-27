using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Globalization;
using Microsoft.Win32;

namespace Deck
{
    // A new account uses the desktop shortcuts view, with no personal app or editor.
    internal sealed class Personal
    {
        const string Key="分组与入口";
        internal string[] Labels=(string[])Store.Defaults.Clone();
        internal string Favorite="",Priority="",Editor="";
        internal bool CopyFirst,Locked;
        internal string EditorName
        {
            get
            {
                if(String.IsNullOrEmpty(Editor))return "";
                string name=Path.GetFileNameWithoutExtension(Editor);
                return Store.Same(name,"Code")?"VS Code":name.Length>24?name.Substring(0,23)+"…":name;
            }
        }
        internal Personal Copy()
        {
            var p=(Personal)MemberwiseClone();p.Labels=(string[])Labels.Clone();return p;
        }
        internal string[] Lines()
        {
            Validate();return new[]{"personal-1",Favorite,Priority,Editor,CopyFirst?"copy":"argument"}.Concat(Labels.Skip(1)).ToArray();
        }
        internal void Validate()
        {
            var seen=new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            for(int i=1;i<=4;i++)
            {
                string name=(Labels[i]??"").Trim();
                if(name.Length==0 || new StringInfo(name).LengthInTextElements>16 || name.Any(Char.IsControl))
                    throw new IOException("每个分组名请填写 1 到 16 个字符。");
                if(!seen.Add(name))throw new IOException("请给四个分组设置不同的名字。");
                Labels[i]=name;
            }
            if(Locked)throw new IOException("原设置无法读取，已保留原设置。请使用原账户和安装位置。");
            if(Favorite!=""&&!LocalRecord.LocalPath(Favorite))throw new IOException("请选择本机文件夹。");
            if(Priority!=""&&(!LocalRecord.LocalPath(Priority)||!Store.Same(Path.GetExtension(Priority),".lnk")))throw new IOException("请选择 Windows 快捷方式。");
            if(Editor!=""&&(!LocalRecord.LocalPath(Editor)||!Store.Same(Path.GetExtension(Editor),".exe")))throw new IOException("请选择本机应用程序。");
        }
        internal void ApplyNames(){Array.Copy(Labels,Store.Groups,Labels.Length);}
        internal void Save(){LocalRecord.Write(Key,Lines());}
        internal static Personal Load()
        {
            try{
                var v=LocalRecord.Read(Key);
                if(v.Length==0)return new Personal();
                if(v.Length!=9||v[0]!="personal-1"||(v[4]!="copy"&&v[4]!="argument"))throw new InvalidDataException();
                var p=new Personal{Favorite=v[1],Priority=v[2],Editor=v[3],CopyFirst=v[4]=="copy"};
                Array.Copy(v,5,p.Labels,1,4);p.Validate();return p;
            }catch{return new Personal{Locked=true};}
        }
        internal ProcessStartInfo Launch(Entry e)
        {
            Validate();
            if(!e.Valid())throw new IOException("原件已更改或不再可用，请重新添加。");
            if(String.IsNullOrEmpty(Editor)||!File.Exists(Editor))throw new IOException("请在“分组与入口”中重新选择打开程序。");
            return new ProcessStartInfo(Editor,CopyFirst?"":Quote(e.Path)){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Editor)};
        }
        internal static string Quote(string path)
        {
            // Windows argv parsers need the final backslash of a drive root to be escaped.
            if(!LocalRecord.LocalPath(path))throw new IOException("请选择本机路径。");
            return "\""+path+(path.EndsWith("\\")?"\\":"")+"\"";
        }
        internal static IEnumerable<string> Candidates()
        {
            // Only offer installed programs as suggestions. Launching requires the user's choice.
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string item in new[]{@"Microsoft VS Code\Code.exe",@"Cursor\Cursor.exe",@"Antigravity\Antigravity.exe",
                                         @"Windsurf\Windsurf.exe",@"Zed\Zed.exe",@"Sublime Text\sublime_text.exe",@"Notepad++\notepad++.exe"})
            {
                string key=@"\Software\Microsoft\Windows\CurrentVersion\App Paths\"+Path.GetFileName(item);
                var choices=new List<string>();
                foreach(string hive in new[]{"HKEY_CURRENT_USER","HKEY_LOCAL_MACHINE"}){
                    try{
                        string reg=Registry.GetValue(hive+key,"",null) as string;
                        if(reg!=null)choices.Add(reg.Trim('"'));
                    }catch{}
                }
                foreach(string baseDir in new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs"),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)})
                    if(!String.IsNullOrEmpty(baseDir))choices.Add(Path.Combine(baseDir,item));
                foreach(string candidate in choices)
                    if(LocalRecord.LocalPath(candidate) && Store.Same(Path.GetExtension(candidate),".exe") && File.Exists(candidate)&&seen.Add(candidate))yield return candidate;
            }
        }
    }
}
