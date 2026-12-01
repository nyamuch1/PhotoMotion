using System.Runtime.InteropServices;

namespace PhotoMotion.P0;

// The Media Foundation callback owns the result until the UI thread takes it.
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class VideoFileOpen : IVideoFileCallback, IDisposable
{
    private readonly object gate = new();
    private nint cancelCookie;
    private nint stream;
    private int result;
    private bool completed;
    private bool disposed;

    public void Start(string path)
    {
        nint callback = Marshal.GetComInterfaceForObject<VideoFileOpen, IVideoFileCallback>(this);
        try
        {
            Marshal.ThrowExceptionForHR(MFBeginCreateFile(1, 0, 0, path, callback, 0, out cancelCookie));
        }
        finally
        {
            Marshal.Release(callback);
        }
    }

    public bool TryTake(out nint openedStream)
    {
        lock (gate)
        {
            openedStream = stream;
            stream = 0;
            Marshal.ThrowExceptionForHR(result);
            return completed;
        }
    }

    public int GetParameters(out uint flags, out uint queue)
    {
        flags = queue = 0;
        return unchecked((int)0x80004001); // E_NOTIMPL uses the default work queue.
    }

    public int Invoke(nint asyncResult)
    {
        int status = MFEndCreateFile(asyncResult, out nint openedStream);
        lock (gate)
        {
            if (!disposed)
            {
                completed = true;
                result = status;
                stream = openedStream;
                return 0;
            }
        }
        if (openedStream != 0)
            Marshal.Release(openedStream);
        return 0;
    }

    public void Dispose()
    {
        nint unused;
        bool pending;
        lock (gate)
        {
            disposed = true;
            unused = stream;
            stream = 0;
            pending = !completed;
        }

        if (cancelCookie != 0)
        {
            if (pending)
                MFCancelCreateFile(cancelCookie);
            Marshal.Release(cancelCookie);
            cancelCookie = 0;
        }
        if (unused != 0)
            Marshal.Release(unused);
    }

    [DllImport("mfplat.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MFBeginCreateFile(int accessMode, int openMode, int flags, string path,
        nint callback, nint state, out nint cancelCookie);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFEndCreateFile(nint result, out nint stream);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCancelCreateFile(nint cancelCookie);
}

[ComVisible(true)]
[Guid("a27003cf-2354-4f2a-8d6a-ab7cff15437e")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IVideoFileCallback
{
    [PreserveSig]
    int GetParameters(out uint flags, out uint queue);

    [PreserveSig]
    int Invoke(nint asyncResult);
}
