using System;

namespace ScriptRecorder.Core
{
    /// <summary>A rectangle in physical screen pixels.</summary>
    public readonly record struct PixelRect(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;
        public int Bottom => Y + Height;
        public int CenterX => X + Width / 2;
        public int CenterY => Y + Height / 2;
        public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
        public bool IsEmpty => Width <= 0 || Height <= 0;

        public static PixelRect FromPoints(int x1, int y1, int x2, int y2) =>
            new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

        public PixelRect Intersect(PixelRect o)
        {
            int x = Math.Max(X, o.X), y = Math.Max(Y, o.Y);
            int r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
            return r > x && b > y ? new PixelRect(x, y, r - x, b - y) : new PixelRect(0, 0, 0, 0);
        }

        /// <summary>Video encoders want even sizes.</summary>
        public PixelRect EvenSized() => new(X, Y, Math.Max(2, Width & ~1), Math.Max(2, Height & ~1));
    }

    public static class Geometry
    {
        /// <summary>Index of the display that contains the centre of <paramref name="rect"/>, or the one it overlaps most.</summary>
        public static int DisplayIndexFor(PixelRect rect, PixelRect[] displays)
        {
            for (int i = 0; i < displays.Length; i++)
                if (displays[i].Contains(rect.CenterX, rect.CenterY)) return i;
            int best = -1; long bestArea = 0;
            for (int i = 0; i < displays.Length; i++)
            {
                var inter = rect.Intersect(displays[i]);
                long area = (long)inter.Width * inter.Height;
                if (area > bestArea) { bestArea = area; best = i; }
            }
            return best;
        }

        /// <summary>Area relative to the display's top-left corner, clipped to that display and even-sized.</summary>
        public static PixelRect ToDisplayLocal(PixelRect area, PixelRect display)
        {
            var clipped = area.Intersect(display);
            return new PixelRect(clipped.X - display.X, clipped.Y - display.Y, clipped.Width, clipped.Height).EvenSized();
        }

        /// <summary>
        /// Where to draw the camera in the video so it matches where the preview bubble sits on screen.
        /// Returns a top-left offset and size in output-video pixels, kept fully inside the video.
        /// </summary>
        public static (int OffsetX, int OffsetY, int Size) CameraPlacement(
            PixelRect bubbleOnScreen, PixelRect recordedOnScreen, int outputWidth, int outputHeight)
        {
            if (recordedOnScreen.IsEmpty || outputWidth <= 0 || outputHeight <= 0) return (0, 0, 0);
            double scale = Math.Min((double)outputWidth / recordedOnScreen.Width, (double)outputHeight / recordedOnScreen.Height);
            int size = (int)Math.Round(Math.Min(bubbleOnScreen.Width, bubbleOnScreen.Height) * scale);
            size = Math.Clamp(size, 2, Math.Min(outputWidth, outputHeight));
            size &= ~1;
            int x = (int)Math.Round((bubbleOnScreen.X - recordedOnScreen.X) * scale);
            int y = (int)Math.Round((bubbleOnScreen.Y - recordedOnScreen.Y) * scale);
            x = Math.Clamp(x, 0, outputWidth - size);
            y = Math.Clamp(y, 0, outputHeight - size);
            return (x, y, size);
        }

        /// <summary>Default bubble spot: bottom-left of the recorded area with a margin.</summary>
        public static PixelRect DefaultBubble(PixelRect recorded, int size, int margin)
        {
            size = Math.Min(size, Math.Min(recorded.Width, recorded.Height) - 2 * margin);
            if (size < 40) size = Math.Max(2, Math.Min(recorded.Width, recorded.Height) / 4);
            return new PixelRect(recorded.X + margin, recorded.Bottom - margin - size, size, size);
        }

        /// <summary>Teleprompter frame: top-centre of the screen, right under the webcam.</summary>
        public static PixelRect PrompterUnderCamera(PixelRect workArea)
        {
            int w = Math.Clamp((int)(workArea.Width * 0.42), 420, 900);
            int h = Math.Clamp((int)(workArea.Height * 0.26), 200, 340);
            w = Math.Min(w, workArea.Width);
            h = Math.Min(h, workArea.Height);
            return new PixelRect(workArea.CenterX - w / 2, workArea.Y, w, h);
        }
    }

    public static class TimeText
    {
        public static string Clock(TimeSpan t) =>
            t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";

        public static string FileName(DateTime now) => $"Recording {now:yyyy-MM-dd} at {now:HH.mm.ss}.mp4";
    }
}
