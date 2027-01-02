using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Deck
{
    internal static partial class Pins
    {
        // Load the original link read-only. Resolve can search for a missing target,
        // update the link or display UI, none of which belong in a dock refresh.
        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IShellLinkW
        {
            [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,IntPtr data,uint flags);
            [PreserveSig]int GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription(IntPtr value,int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string value);
            [PreserveSig]int GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string path);
            [PreserveSig]int GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder value,int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string value);
            void GetHotkey(out ushort key);
            void SetHotkey(ushort key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            [PreserveSig]int GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,out int index);
        }
        internal static object NewShellLink()
        {
            return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
        }
        static bool ReadTarget(IShellLinkW shell,Pin pin)
        {
            var path=new StringBuilder(260);
            const uint rawPath=4;
            if(shell.GetPath(path,path.Capacity,IntPtr.Zero,rawPath)==0 && path.Length>0)
            {
                pin.Target=Environment.ExpandEnvironmentVariables(path.ToString());
                pin.IdentityIncomplete=path.Length>=path.Capacity-1;
                return true;
            }
            // AppsFolder, Control Panel and other virtual Shell destinations may
            // have a valid PIDL without any filesystem path.
            IntPtr pidl=IntPtr.Zero;
            try
            {
                if(shell.GetIDList(out pidl)!=0 || pidl==IntPtr.Zero)return false;
                pin.Target=ShellName(pidl,0x80058000); // SIGDN_FILESYSPATH
                if(!String.IsNullOrWhiteSpace(pin.Target))return true;
                pin.NamespaceTarget=ShellName(pidl,0x80028000); // SIGDN_DESKTOPABSOLUTEPARSING
                return !String.IsNullOrWhiteSpace(pin.NamespaceTarget);
            }
            finally{if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);}
        }
        static bool ReadLink(Pin pin)
        {
            object obj=null;
            try
            {
                obj=NewShellLink();
                ((IPersistFile)obj).Load(pin.Link,0);
                var shell=(IShellLinkW)obj;
                if(!ReadTarget(shell,pin))return false;
                var buffer=new StringBuilder(1024);
                // IShellLinkW can return a truncated string with S_OK. A link's
                // StringData length is a WORD, so retry at the full format limit.
                int code=shell.GetArguments(buffer,buffer.Capacity);
                if(code!=0 || buffer.Length>=buffer.Capacity-1)
                {
                    buffer=new StringBuilder(65537);
                    code=shell.GetArguments(buffer,buffer.Capacity);
                }
                pin.IdentityIncomplete|=code!=0 || buffer.Length>=buffer.Capacity-1;
                pin.Arguments=buffer.ToString();
                buffer.Clear();
                code=shell.GetWorkingDirectory(buffer,buffer.Capacity);
                pin.IdentityIncomplete|=code!=0 || buffer.Length>=259;
                pin.WorkingDirectory=Environment.ExpandEnvironmentVariables(buffer.ToString());
                buffer.Clear();int index;
                if(shell.GetIconLocation(buffer,buffer.Capacity,out index)==0)
                    pin.IconPath=Environment.ExpandEnvironmentVariables(buffer.ToString().Trim(' ','"'));
                if(BrowserWindows.Supports(pin.Target))pin.BrowserAppId=BrowserWindows.LinkId(obj);
                return true;
            }
            catch(COMException){return false;}
            catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
            catch(ArgumentException){return false;}
            finally{if(obj!=null)Marshal.ReleaseComObject(obj);}
        }
    }
}
