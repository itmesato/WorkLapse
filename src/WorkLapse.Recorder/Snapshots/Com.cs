using System.Runtime.InteropServices;

namespace WorkLapse.Snapshots;

/// <summary>Minimal COM calls by vtable position. Positions come from the Windows SDK headers.</summary>
static unsafe class Com
{
    public static void* Slot(nint obj, int index) => (*(void***)obj)[index];

    public static void Release(nint obj)
    {
        if (obj != 0) ((delegate* unmanaged<nint, uint>)Slot(obj, 2))(obj);
    }

    public static void Check(int hr)
    {
        if (hr < 0) throw new COMException($"Windows error 0x{hr:X8}", hr);
    }

    /// <summary>Returns 0 when the object doesn't support the interface.</summary>
    public static nint As(nint obj, Guid iid)
    {
        nint result = 0;
        ((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(obj, 0))(obj, &iid, &result);
        return result;
    }
}
