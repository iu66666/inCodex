using System;
using System.Runtime.InteropServices;

internal static class TaskbarIdentity {
    const string AppId=Launcher.Family+"!App";
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Store {
        void GetCount(out uint count);
        void GetAt(uint index,out Key key);
        void GetValue(ref Key key,out Value value);
        void SetValue(ref Key key,ref Value value);
        void Commit();
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Key { public Guid format; public int id; }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Value {
        [FieldOffset(0)] public ushort type;
        [FieldOffset(8)] public IntPtr text;
    }
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHGetPropertyStoreForWindow(IntPtr window,ref Guid iid,out Store store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value value);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);

    public static bool Apply(IntPtr window,int processId) {
        int pid;
        GetWindowThreadProcessId(window,out pid);
        if(pid!=processId)return false;
        var iid=typeof(Store).GUID;
        Store store=null;
        var key=new Key{format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),id=5};
        try {
            SHGetPropertyStoreForWindow(window,ref iid,out store);
            Value old;
            store.GetValue(ref key,out old);
            try {
                if(old.type!=0)return old.type==31 && Marshal.PtrToStringUni(old.text)==AppId;
            } finally { PropVariantClear(ref old); }
            var value=new Value{type=31,text=Marshal.StringToCoTaskMemUni(AppId)};
            try {store.SetValue(ref key,ref value);store.Commit();}
            finally {PropVariantClear(ref value);}
            return true;
        } catch(COMException){return false;}
        catch(UnauthorizedAccessException){return false;}
        finally {if(store!=null)Marshal.ReleaseComObject(store);}
    }
}
