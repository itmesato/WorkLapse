using System.Runtime.InteropServices;
using static WorkLapse.Snapshots.Com;

namespace WorkLapse.Snapshots;

/// <summary>
/// Method 2: Windows.Graphics.Capture. The desktop hands over a copy on the graphics card and is not made to wait.
/// Costs a graphics device, which the finished app would keep in a helper process.
/// </summary>
sealed unsafe partial class GpuCapture : IDisposable
{
    const int Bgra8 = 87, StillDrawing = unchecked((int)0x887A000A);
    static readonly Guid DxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    static readonly Guid Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    static readonly Guid SurfaceAccess = new("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1");
    static readonly Guid ItemInterop = new("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
    static readonly Guid CaptureItem = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
    static readonly Guid PoolStatics2 = new("589b103f-6bbc-5df5-a991-02e28b3b66d5");
    static readonly Guid Session2 = new("2c39ae40-7d2e-5044-804e-8b6799d4cf9e");
    static readonly Guid Session3 = new("f2cdd966-22ae-5ea1-9596-3a289344c3be");
    static readonly Guid Closable = new("30d5a829-7fa4-4026-83bb-d75bae4ea99e");

    nint device, context, winrtDevice, itemFactory, poolFactory;

    public GpuCapture()
    {
        RoInitialize(1); // multithreaded; harmless if already set
        try
        {
            Check(D3D11CreateDevice(0, 1 /* hardware */, 0, 0x20 /* BGRA */, 0, 0, 7, out device, 0, out context));
            nint dxgi = As(device, DxgiDevice);
            try { Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out winrtDevice)); }
            finally { Release(dxgi); }
            itemFactory = Factory("Windows.Graphics.Capture.GraphicsCaptureItem", ItemInterop);
            poolFactory = Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool", PoolStatics2);
        }
        catch { Dispose(); throw; }
    }

    public Frame Capture(Screen screen)
    {
        nint item = 0, pool = 0, session = 0, frame = 0, surface = 0, access = 0, texture = 0, staging = 0;
        try
        {
            Guid iid = CaptureItem;
            Check(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)Slot(itemFactory, 4))(itemFactory, screen.Handle, &iid, &item)); // CreateForMonitor
            long size = (uint)screen.Width | ((long)screen.Height << 32);
            Check(((delegate* unmanaged<nint, nint, int, int, long, nint*, int>)Slot(poolFactory, 6))(poolFactory, winrtDevice, Bgra8, 1, size, &pool)); // CreateFreeThreaded
            Check(((delegate* unmanaged<nint, nint, nint*, int>)Slot(pool, 10))(pool, item, &session)); // CreateCaptureSession
            TurnOff(session, Session2); // cursor
            TurnOff(session, Session3); // yellow border
            Check(((delegate* unmanaged<nint, int>)Slot(session, 6))(session)); // StartCapture

            long deadline = Environment.TickCount64 + 1000;
            while (true)
            {
                Check(((delegate* unmanaged<nint, nint*, int>)Slot(pool, 7))(pool, &frame)); // TryGetNextFrame
                if (frame != 0) break;
                if (Environment.TickCount64 > deadline) throw new TimeoutException("Windows sent no frame within 1 second.");
                Thread.Sleep(1);
            }
            Check(((delegate* unmanaged<nint, nint*, int>)Slot(frame, 6))(frame, &surface)); // get_Surface
            access = As(surface, SurfaceAccess);
            iid = Texture2D;
            Check(((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(access, 3))(access, &iid, &texture)); // GetInterface

            // Width, height, mips, array, format, samples, quality, staging, bind, CPU read, misc.
            int* desc = stackalloc int[11] { screen.Width, screen.Height, 1, 1, Bgra8, 1, 0, 3, 0, 0x20000, 0 };
            Check(((delegate* unmanaged<nint, int*, nint, nint*, int>)Slot(device, 5))(device, desc, 0, &staging)); // CreateTexture2D
            ((delegate* unmanaged<nint, nint, nint, void>)Slot(context, 47))(context, staging, texture); // CopyResource
            ((delegate* unmanaged<nint, void>)Slot(context, 111))(context); // Flush

            Mapped mapped = default;
            while (true) // never block the graphics driver; ask again until the copy is ready
            {
                int hr = ((delegate* unmanaged<nint, nint, uint, int, uint, Mapped*, int>)Slot(context, 14))(context, staging, 0, 1 /* read */, 0x100000 /* don't wait */, &mapped);
                if (hr != StillDrawing) { Check(hr); break; }
                Thread.Sleep(1);
            }
            nint owned = staging;
            staging = 0;
            return new Frame(screen.Width, screen.Height, (byte*)mapped.Data, mapped.RowPitch, () =>
            {
                ((delegate* unmanaged<nint, nint, uint, void>)Slot(context, 15))(context, owned, 0); // Unmap
                Release(owned);
                ((delegate* unmanaged<nint, void>)Slot(context, 111))(context); // Flush, so the memory really goes
            });
        }
        finally
        {
            Release(staging); Release(texture); Release(access); Release(surface);
            Close(frame); Close(session); Close(pool);
            Release(item);
        }
    }

    public void Dispose()
    {
        Release(poolFactory); Release(itemFactory); Release(winrtDevice); Release(context); Release(device);
        poolFactory = itemFactory = winrtDevice = context = device = 0;
    }

    static void TurnOff(nint session, Guid iid)
    {
        nint options = As(session, iid);
        if (options == 0) return;
        ((delegate* unmanaged<nint, byte, int>)Slot(options, 7))(options, 0);
        Release(options);
    }

    static void Close(nint obj)
    {
        if (obj == 0) return;
        nint closable = As(obj, Closable);
        if (closable != 0) ((delegate* unmanaged<nint, int>)Slot(closable, 6))(closable);
        Release(closable);
        Release(obj);
    }

    static nint Factory(string name, Guid iid)
    {
        fixed (char* n = name)
        {
            Check(WindowsCreateString(n, name.Length, out nint text));
            try { Check(RoGetActivationFactory(text, iid, out nint factory)); return factory; }
            finally { WindowsDeleteString(text); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Mapped { public nint Data; public int RowPitch, DepthPitch; }

    [LibraryImport("combase")] private static partial int RoInitialize(int type);
    [LibraryImport("combase")] private static partial int WindowsCreateString(char* text, int length, out nint result);
    [LibraryImport("combase")] private static partial int WindowsDeleteString(nint text);
    [LibraryImport("combase")] private static partial int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [LibraryImport("d3d11")] private static partial int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, nint levels, uint levelCount, uint sdk, out nint device, nint level, out nint context);
    [LibraryImport("d3d11")] private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);
}
