using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhotoMotion.P0;

// Media Foundation decodes asynchronously. The UI thread owns the engine and
// copies only completed frames into the bitmap used by the desktop and preview.
internal sealed unsafe class VideoDecoder : IDisposable
{
    private const uint MfVersion = 0x00020070;
    private const uint DisableLocalPlugins = 0x10;
    private const uint Bgrx8 = 88; // DXGI_FORMAT_B8G8R8X8_UNORM
    private const uint CacheOnLoad = 2;
    private static readonly Guid FactoryClass = new("b44392da-499b-446b-a4cb-005fead0e6d5");
    private static readonly Guid FactoryInterface = new("4d645ace-26aa-4688-9be1-df3516990b93");
    private static readonly Guid EngineExInterface = new("83015ead-b1e6-40d0-a98a-37145ffe1ad1");
    private static readonly Guid WicClass = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
    private static readonly Guid WicInterface = new("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
    private static readonly Guid BgrPixelFormat = new("6fddc324-4e03-4bfe-b185-3d77768dc90e");
    private static readonly Guid CallbackKey = new("c60381b8-83a4-41f8-a3d0-de05076849a9");
    private static readonly Guid OutputFormatKey = new("5066893c-8cf9-42bc-8b8a-472212e52726");

    private readonly VideoNotifications notifications = new();
    private readonly VideoFileOpen file = new();
    private readonly string fileName;
    private nint engine;
    private nint stream;
    private nint wicBitmap;
    private Size frameSize;
    private Size nativeSize;
    private Size targetSize;
    private bool started;
    private bool playRequested;
    private bool playing;

    public bool Failed => notifications.Failed;
    public bool Ended => notifications.Ended;
    public bool HasNoVideo => notifications.MetadataReady &&
        ((delegate* unmanaged[Stdcall]<nint, int>)Slot(engine, 38))(engine) == 0; // IMFMediaEngine::HasVideo

    public VideoDecoder(string path)
    {
        fileName = Path.GetFileName(path);
        nint factory = 0, attributes = 0, callback = 0, baseEngine = 0;
        try
        {
            Check(MFStartup(MfVersion, 0));
            started = true;
            Check(MFCreateAttributes(out attributes, 2));
            callback = Marshal.GetComInterfaceForObject<VideoNotifications, IVideoNotifications>(notifications);
            Check(((delegate* unmanaged[Stdcall]<nint, in Guid, nint, int>)Slot(attributes, 27))
                (attributes, CallbackKey, callback)); // IMFAttributes::SetUnknown
            Check(((delegate* unmanaged[Stdcall]<nint, in Guid, uint, int>)Slot(attributes, 21))
                (attributes, OutputFormatKey, Bgrx8)); // IMFAttributes::SetUINT32
            Check(CoCreateInstance(FactoryClass, 0, 1, FactoryInterface, out factory));
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, out nint, int>)Slot(factory, 3))
                (factory, DisableLocalPlugins, attributes, out baseEngine)); // IMFMediaEngineClassFactory::CreateInstance
            Check(Marshal.QueryInterface(baseEngine, in EngineExInterface, out engine));
            Check(((delegate* unmanaged[Stdcall]<nint, int, int>)Slot(engine, 35))(engine, 1)); // SetMuted

            file.Start(path);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            Release(ref baseEngine);
            Release(ref callback);
            Release(ref attributes);
            Release(ref factory);
        }
    }

    public void SetPlaying(bool enabled)
    {
        playRequested = enabled;
        if (stream != 0)
            UpdatePlayback();
    }

    private void UpdatePlayback()
    {
        if (playing == playRequested)
            return;
        Check(((delegate* unmanaged[Stdcall]<nint, int>)Slot(engine, playRequested ? 32 : 33))(engine)); // Play / Pause
        playing = playRequested;
    }

    public bool CopyFrame(ref Bitmap? frame, Size viewport = default)
    {
        if (stream == 0)
        {
            if (!file.TryTake(out stream))
                return false;
            nint name = Marshal.StringToBSTR(fileName);
            try
            {
                Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)Slot(engine, 45))
                    (engine, stream, name)); // IMFMediaEngineEx::SetSourceFromByteStream
            }
            finally
            {
                Marshal.FreeBSTR(name);
            }
            UpdatePlayback();
        }

        int result = ((delegate* unmanaged[Stdcall]<nint, out long, int>)Slot(engine, 44))
            (engine, out _); // OnVideoStreamTick
        Check(result);
        if (result != 0)
            return false;

        Check(((delegate* unmanaged[Stdcall]<nint, out int, out int, int>)Slot(engine, 40))
            (engine, out int width, out int height)); // GetNativeVideoSize
        if (width <= 0 || height <= 0)
            return false;
        Size size = new(width, height);
        if (nativeSize != size || targetSize != viewport)
        {
            const double maxPixels = 3840.0 * 1080;
            double scale = Math.Min(1, Math.Min(3840.0 / Math.Max(width, height), Math.Sqrt(maxPixels / ((double)width * height))));
            if (viewport.Width > 0 && viewport.Height > 0)
                scale = Math.Min(scale, Math.Max((double)viewport.Width / width, (double)viewport.Height / height));
            ResizeBuffer(new Size(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale))));
            nativeSize = size;
            targetSize = viewport;
        }

        var destination = new Native.Rect { Right = frameSize.Width, Bottom = frameSize.Height };
        Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, in Native.Rect, nint, int>)Slot(engine, 43))
            (engine, wicBitmap, 0, destination, 0)); // TransferVideoFrame

        var area = new Rectangle(Point.Empty, frameSize);
        Bitmap? replacement = frame?.Size == frameSize ? null : new Bitmap(frameSize.Width, frameSize.Height, PixelFormat.Format32bppRgb);
        try
        {
            Bitmap target = replacement ?? frame!;
            BitmapData bits = target.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                Check(((delegate* unmanaged[Stdcall]<nint, nint, int, int, nint, int>)Slot(wicBitmap, 7))
                    (wicBitmap, 0, bits.Stride, checked(bits.Stride * frameSize.Height), bits.Scan0)); // IWICBitmapSource::CopyPixels
            }
            finally
            {
                target.UnlockBits(bits);
            }

            if (replacement is not null)
            {
                frame?.Dispose();
                frame = replacement;
                replacement = null;
            }
            return true;
        }
        finally
        {
            replacement?.Dispose();
        }
    }

    private void ResizeBuffer(Size size)
    {
        if (wicBitmap != 0 && size == frameSize)
            return;
        Release(ref wicBitmap);
        Check(CoCreateInstance(WicClass, 0, 1, WicInterface, out nint factory));
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, int, int, in Guid, uint, out nint, int>)Slot(factory, 17))
                (factory, size.Width, size.Height, BgrPixelFormat, CacheOnLoad, out wicBitmap)); // IWICImagingFactory::CreateBitmap
            frameSize = size;
        }
        finally
        {
            Release(ref factory);
        }
    }

    public void Dispose()
    {
        file.Dispose();
        if (engine != 0)
            _ = ((delegate* unmanaged[Stdcall]<nint, int>)Slot(engine, 42))(engine); // Shutdown
        Release(ref engine);
        Release(ref stream);
        Release(ref wicBitmap);
        if (started)
        {
            MFShutdown();
            started = false;
        }
    }

    // Indices refer to the Windows SDK COM vtables, including IUnknown.
    private static void* Slot(nint instance, int index) => (*(void***)instance)[index];
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    private static void Release(ref nint pointer)
    {
        if (pointer != 0)
        {
            Marshal.Release(pointer);
            pointer = 0;
        }
    }

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateAttributes(out nint attributes, uint initialSize);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);
}

[ComVisible(true)]
[Guid("fee7c112-e776-42b5-9bbf-0048524e2bd5")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IVideoNotifications
{
    [PreserveSig]
    int EventNotify(uint eventCode, nuint param1, uint param2);
}

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class VideoNotifications : IVideoNotifications
{
    public volatile bool Failed;
    public volatile bool Ended;
    public volatile bool MetadataReady;

    public int EventNotify(uint eventCode, nuint param1, uint param2)
    {
        switch (eventCode)
        {
            case 5: // ERROR
            case 1012: // RESOURCELOST
            case 1014: // STREAMRENDERINGERROR
                Failed = true;
                break;
            case 10: // LOADEDMETADATA
                MetadataReady = true;
                break;
            case 19: // ENDED
                Ended = true;
                break;
        }
        return 0;
    }
}
