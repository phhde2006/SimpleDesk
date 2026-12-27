using System;
using System.Runtime.InteropServices;

namespace Deck
{
    internal static class DesktopIcons
    {
        const int SWC_DESKTOP = 8, SWFO_NEEDDISPATCH = 1;
        const uint FWF_NOICONS = 0x1000;

        internal static bool Hidden { get { return Access(null); } }
        internal static void SetHidden(bool hidden) { Access(hidden); }

        // Always acquire the active desktop view on this STA. Explorer can restart
        // between deployment and restore, and its registry cache can be stale.
        static bool Access(bool? target)
        {
            IShellWindows windows = null;
            object desktop = null;
            IShellBrowser browser = null;
            IShellView view = null;
            string action = "连接 Windows 资源管理器";
            try
            {
                windows = (IShellWindows)new ShellWindows();
                object location = 0, root = null; // CSIDL_DESKTOP, VT_EMPTY
                int hwnd;
                action = "获取 Windows 桌面";
                Check(windows.FindWindowSW(ref location, ref root, SWC_DESKTOP,
                    out hwnd, SWFO_NEEDDISPATCH, out desktop), action);
                if (desktop == null) throw new InvalidOperationException("找不到 Windows 桌面，请在资源管理器启动后重试。");

                Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); // SID_STopLevelBrowser
                Guid iid = typeof(IShellBrowser).GUID;
                Check(((IServiceProvider)desktop).QueryService(ref service, ref iid, out browser), action);
                if (browser == null) throw new InvalidOperationException("Windows 桌面服务不可用。");
                Check(browser.QueryActiveShellView(out view), action);
                var folder = view as IFolderView2;
                if (folder == null) throw new InvalidOperationException("当前桌面不支持控制图标显示。");

                action = "读取桌面图标状态";
                uint flags;
                Check(folder.GetCurrentFolderFlags(out flags), action);
                bool hidden = (flags & FWF_NOICONS) != 0;
                if (!target.HasValue || target.Value == hidden) return hidden;

                action = target.Value ? "隐藏桌面图标" : "显示桌面图标";
                Check(folder.SetCurrentFolderFlags(FWF_NOICONS, target.Value ? FWF_NOICONS : 0u), action);
                Check(folder.GetCurrentFolderFlags(out flags), "核对桌面图标状态");
                if (((flags & FWF_NOICONS) != 0) != target.Value)
                    throw new InvalidOperationException(action + "未生效，请检查资源管理器后重试。");
                return target.Value;
            }
            catch (Exception e)
            {
                if (e is InvalidOperationException) throw;
                throw new InvalidOperationException(action + "失败（0x" + e.HResult.ToString("X8") + "）。", e);
            }
            finally
            {
                // The casts to IFolderView2 and IServiceProvider share the original RCWs.
                if (view != null) Marshal.ReleaseComObject(view);
                if (browser != null) Marshal.ReleaseComObject(browser);
                if (desktop != null) Marshal.ReleaseComObject(desktop);
                if (windows != null) Marshal.ReleaseComObject(windows);
            }
        }

        static void Check(int hr, string action)
        {
            if (hr != 0)
                throw new InvalidOperationException(action + "失败（0x" + hr.ToString("X8") + "），请确认资源管理器已启动。");
        }

        // Unused methods only reserve their original vtable slots in ExDisp.h
        // and ShObjIdl_core.h. Only the PreserveSig members below are callable.
        [ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")]
        class ShellWindows { }

        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IShellWindows
        {
            void Count(); void Item(); void NewEnum(); void Register();
            void RegisterPending(); void Revoke(); void OnNavigate(); void OnActivated();
            [PreserveSig] int FindWindowSW([In] ref object location, [In] ref object root, int kind,
                out int hwnd, int options, [MarshalAs(UnmanagedType.IDispatch)] out object desktop);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            [PreserveSig] int QueryService(ref Guid service, ref Guid iid, out IShellBrowser browser);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser
        {
            void GetWindow(); void ContextSensitiveHelp(); void InsertMenusSB(); void SetMenuSB();
            void RemoveMenusSB(); void SetStatusTextSB(); void EnableModelessSB(); void TranslateAcceleratorSB();
            void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
            [PreserveSig] int QueryActiveShellView(out IShellView view);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellView { }

        [ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFolderView2
        {
            void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder(); void Item();
            void ItemCount(); void Items(); void GetSelectionMarkedItem(); void GetFocusedItem();
            void GetItemPosition(); void GetSpacing(); void GetDefaultSpacing(); void GetAutoArrange();
            void SelectItem(); void SelectAndPositionItems(); void SetGroupBy(); void GetGroupBy();
            void SetViewProperty(); void GetViewProperty(); void SetTileViewProperties();
            void SetExtendedTileViewProperties(); void SetText();
            [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
            [PreserveSig] int GetCurrentFolderFlags(out uint flags);
        }
    }
}
