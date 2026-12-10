using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScriptRecorder
{
    internal static class Icons
    {
        private static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource ForFile(string path)
        {
            if (Cache.TryGetValue(path, out var cached)) return cached;
            ImageSource result = null;
            try
            {
                using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    if (icon != null)
                    {
                        var bmp = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        bmp.Freeze();
                        result = bmp;
                    }
                }
            }
            catch
            {
                // No icon; the list shows the title only.
            }
            Cache[path] = result;
            return result;
        }
    }
}
