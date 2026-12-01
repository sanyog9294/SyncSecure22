using System;
using System.Collections.Generic;
using SyncSecure22.Models;

namespace SyncSecure22.Services
{
    public static class ClipboardService
    {
        public static List<FileItemInfo> CopiedItems { get; private set; } = new List<FileItemInfo>();
        public static DeviceConnection SourceDevice { get; private set; }
        public static bool IsCut { get; private set; }

        public static event Action ClipboardChanged;

        public static void SetClipboard(List<FileItemInfo> items, DeviceConnection sourceDev, bool isCut = false)
        {
            CopiedItems = new List<FileItemInfo>(items);
            SourceDevice = sourceDev;
            IsCut = isCut;
            ClipboardChanged?.Invoke();
        }

        public static void Clear()
        {
            CopiedItems.Clear();
            SourceDevice = null;
            IsCut = false;
            ClipboardChanged?.Invoke();
        }

        public static bool HasItems => CopiedItems != null && CopiedItems.Count > 0;
    }
}

