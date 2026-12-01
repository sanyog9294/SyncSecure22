using System;

namespace SyncSecure22.Models
{
    public class FileItemInfo
    {
        public string Name { get; set; } = "";
        public string FullPath { get; set; } = "";
        public bool IsDirectory { get; set; }
        public bool IsParentDirectory { get; set; }
        public long Length { get; set; }
        public DateTime LastWriteTime { get; set; }
        public string Extension { get; set; } = "";
        public string CustomType { get; set; } = "";
        public string CustomSizeText { get; set; } = "";

        public string FormattedSize
        {
            get
            {
                if (IsDirectory || IsParentDirectory) return "<DIR>";
                return FormatBytes(Length);
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024)
                return $"{bytes} B";
            if (bytes < 1024L * 1024)
                return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024L * 1024 * 1024)
                return $"{bytes / (1024.0 * 1024.0):F2} MB";
            if (bytes < 1024L * 1024 * 1024 * 1024)
                return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
            return $"{bytes / (1024.0 * 1024.0 * 1024.0 * 1024.0):F2} TB";
        }

        public static string FormatSpeed(double bytesPerSec)
        {
            if (bytesPerSec <= 0) return "0.0 KB/s";
            if (bytesPerSec < 1024)
                return $"{bytesPerSec:F0} B/s";
            if (bytesPerSec < 1024.0 * 1024.0) // Below 1 MB/s, ALWAYS display in KB/s (e.g. 250.0 KB/s, 999.0 KB/s)
                return $"{bytesPerSec / 1024.0:F1} KB/s";
            if (bytesPerSec < 1024.0 * 1024.0 * 1024.0)
                return $"{bytesPerSec / (1024.0 * 1024.0):F2} MB/s";
            return $"{bytesPerSec / (1024.0 * 1024.0 * 1024.0):F2} GB/s";
        }
    }
}

