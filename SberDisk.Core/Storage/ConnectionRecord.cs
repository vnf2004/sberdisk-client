namespace SberDisk.Core.Storage;

public sealed class ConnectionRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string DriveLetter { get; set; } = "Z";

    public string ShareUrl { get; set; } = "";

    public bool AutoConnect { get; set; } = true;

    public bool ReadOnly { get; set; } = true;

    public string? DisplayName { get; set; }

    public string ShareToken => ShareLink.ExtractToken(ShareUrl);
}
