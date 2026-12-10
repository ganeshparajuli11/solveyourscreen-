using ScriptRecorder.Core;
using Xunit;

public class GeometryTests
{
    [Fact]
    public void Intersect_ClipsAndHandlesNoOverlap()
    {
        var a = new PixelRect(0, 0, 100, 100);
        Assert.Equal(new PixelRect(50, 50, 50, 50), a.Intersect(new PixelRect(50, 50, 200, 200)));
        Assert.True(a.Intersect(new PixelRect(200, 200, 10, 10)).IsEmpty);
    }

    [Fact]
    public void EvenSized_RoundsDown()
    {
        Assert.Equal(new PixelRect(3, 3, 100, 50), new PixelRect(3, 3, 101, 51).EvenSized());
    }

    [Fact]
    public void FromPoints_WorksInAnyDirection()
    {
        Assert.Equal(new PixelRect(10, 20, 30, 40), PixelRect.FromPoints(40, 60, 10, 20));
    }

    [Fact]
    public void DisplayIndexFor_PicksDisplayUnderCentre_IncludingNegativeCoords()
    {
        var displays = new[] { new PixelRect(0, 0, 1920, 1080), new PixelRect(-1280, 0, 1280, 1024) };
        Assert.Equal(0, Geometry.DisplayIndexFor(new PixelRect(100, 100, 300, 300), displays));
        Assert.Equal(1, Geometry.DisplayIndexFor(new PixelRect(-900, 100, 300, 300), displays));
        Assert.Equal(-1, Geometry.DisplayIndexFor(new PixelRect(5000, 5000, 10, 10), displays));
    }

    [Fact]
    public void ToDisplayLocal_OffsetsByDisplayOrigin()
    {
        var local = Geometry.ToDisplayLocal(new PixelRect(-1000, 100, 401, 301), new PixelRect(-1280, 0, 1280, 1024));
        Assert.Equal(new PixelRect(280, 100, 400, 300), local);
    }

    [Fact]
    public void CameraPlacement_SameSize_MatchesScreenPosition()
    {
        var (x, y, size) = Geometry.CameraPlacement(new PixelRect(32, 828, 220, 220), new PixelRect(0, 0, 1920, 1080), 1920, 1080);
        Assert.Equal((32, 828, 220), (x, y, size));
    }

    [Fact]
    public void CameraPlacement_ScalesDownTo1080p()
    {
        var (x, y, size) = Geometry.CameraPlacement(new PixelRect(64, 1656, 440, 440), new PixelRect(0, 0, 3840, 2160), 1920, 1080);
        Assert.Equal((32, 828, 220), (x, y, size));
    }

    [Fact]
    public void CameraPlacement_KeepsCameraInsideVideo()
    {
        var (x, y, size) = Geometry.CameraPlacement(new PixelRect(1900, 1000, 220, 220), new PixelRect(0, 0, 1920, 1080), 1920, 1080);
        Assert.True(x + size <= 1920 && y + size <= 1080 && x >= 0 && y >= 0);
    }

    [Fact]
    public void CameraPlacement_RelativeToRecordedArea()
    {
        var (x, y, _) = Geometry.CameraPlacement(new PixelRect(550, 450, 100, 100), new PixelRect(500, 400, 800, 600), 800, 600);
        Assert.Equal((50, 50), (x, y));
    }

    [Fact]
    public void DefaultBubble_BottomLeftInside()
    {
        var b = Geometry.DefaultBubble(new PixelRect(0, 0, 1920, 1080), 220, 32);
        Assert.Equal(new PixelRect(32, 828, 220, 220), b);
        var small = Geometry.DefaultBubble(new PixelRect(100, 100, 200, 150), 220, 32);
        Assert.True(small.X >= 100 && small.Bottom <= 250 && small.Width > 0);
    }

    [Fact]
    public void Prompter_IsTopCentreOfWorkArea()
    {
        var wa = new PixelRect(0, 0, 1920, 1040);
        var p = Geometry.PrompterUnderCamera(wa);
        Assert.Equal(0, p.Y);
        Assert.InRange(p.CenterX, 958, 962);
        Assert.InRange(p.Width, 420, 900);
    }
}

public class TextAndSettingsTests
{
    [Fact]
    public void Clock_Formats()
    {
        Assert.Equal("00:05", TimeText.Clock(TimeSpan.FromSeconds(5)));
        Assert.Equal("1:02:03", TimeText.Clock(new TimeSpan(1, 2, 3)));
    }

    [Fact]
    public void FileName_HasNoIllegalCharacters()
    {
        var name = TimeText.FileName(new DateTime(2026, 12, 10, 9, 5, 7));
        Assert.Equal("Recording 2026-12-10 at 09.05.07.mp4", name);
        Assert.DoesNotContain(':', name);
    }

    [Fact]
    public void Settings_RoundTrip_AndSanitize()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var s = new AppSettings { Fps = 30, Script = "hello", BubbleSize = 9999, BubbleX = -500 };
            s.Save(path);
            var back = AppSettings.Load(path);
            Assert.Equal(30, back.Fps);
            Assert.Equal("hello", back.Script);
            Assert.Equal(420, back.BubbleSize);
            Assert.Equal(-500, back.BubbleX);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Settings_BrokenFile_FallsBackToDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        File.WriteAllText(path, "{ not json");
        try { Assert.Equal(60, AppSettings.Load(path).Fps); }
        finally { File.Delete(path); }
    }
}
