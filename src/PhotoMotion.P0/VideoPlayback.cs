using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhotoMotion.P0;

internal sealed class VideoPlayback(string path) : IDisposable
{
    private VideoDecoder? decoder;
    private Bitmap? frame;
    private long firstFrameDeadline;

    public string Path => path;
    public bool HasFrame => frame is not null;
    public bool FrameChanged { get; private set; }
    public bool Finished { get; private set; }
    public Size? Size => frame?.Size;

    public void Advance(bool paused, Size viewport)
    {
        FrameChanged = false;
        if (Finished)
            return;

        try
        {
            if (decoder is null)
            {
                decoder = new VideoDecoder(path);
                firstFrameDeadline = Environment.TickCount64 + 15_000;
            }
            if (decoder.Failed || decoder.HasNoVideo || (!HasFrame && Environment.TickCount64 >= firstFrameDeadline))
            {
                Finish();
                return;
            }

            // Decode a first frame for a pending selection, then park it until it becomes current.
            decoder.SetPlaying(!paused || !HasFrame);
            if ((!paused || !HasFrame) && decoder.CopyFrame(ref frame, viewport))
            {
                FrameChanged = true;
                if (paused)
                    decoder.SetPlaying(false);
            }
            if (decoder.Ended)
                Finish();
        }
        catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or ArgumentException or
            DllNotFoundException or EntryPointNotFoundException)
        {
            Finish();
        }
    }

    public void Paint(Graphics graphics, Rectangle area, ImageAttributes? attributes = null)
    {
        if (frame is null)
            return;
        RectangleF crop = PhotoSizing.GetCoverCrop(frame.Size, area.Size);
        graphics.DrawImage(frame, area, crop.X, crop.Y, crop.Width, crop.Height, GraphicsUnit.Pixel, attributes);
    }

    private void Finish()
    {
        decoder?.Dispose();
        decoder = null;
        Finished = true;
    }

    public void Dispose()
    {
        Finish();
        frame?.Dispose();
        frame = null;
    }
}
