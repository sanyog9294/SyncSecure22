using System;

namespace SyncSecure22.Models
{
    public enum TransferStatus
    {
        Queued,
        Connecting,
        Transferring,
        Paused,
        Completed,
        Failed,
        Retrying,
        Skipped,
        Cancelled
    }

    public class TransferTask
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string BatchId { get; set; } = "";
        public long BatchTotalBytes { get; set; }
        public string SourcePath { get; set; } = "";
        public string DestinationPath { get; set; } = "";
        public bool SourceIsRemote { get; set; }
        public bool DestinationIsRemote { get; set; }
        public DeviceConnection SourceDevice { get; set; }
        public DeviceConnection DestinationDevice { get; set; }
        public bool IsDirectory { get; set; }
        public long TotalBytes { get; set; }
        public long TransferredBytes { get; set; }
        public TransferStatus Status { get; set; } = TransferStatus.Queued;
        public string StatusMessage { get; set; } = "In Queue";
        public double SpeedBytesPerSec { get; set; }
        public int RetryCount { get; set; }
        public int FileIndex { get; set; } = 1;
        public int TotalFiles { get; set; } = 1;
        public DateTime StartTime { get; set; } = DateTime.Now;

        public double ProgressPercentage
        {
            get
            {
                if (TotalBytes <= 0) return 0;
                double pct = (double)TransferredBytes / TotalBytes * 100.0;
                return Math.Min(100.0, Math.Max(0.0, pct));
            }
        }
    }
}

