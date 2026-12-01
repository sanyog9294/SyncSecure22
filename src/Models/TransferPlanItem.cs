namespace SyncSecure22.Models
{
    public class TransferPlanItem
    {
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }
        public bool IsDirectory { get; set; }
        public long FileSize { get; set; }
    }
}

