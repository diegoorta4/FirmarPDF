using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Storage;

namespace FirmaPdf.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "FirmaPdfTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Signatures_are_kept_between_sessions()
    {
        var signature = Marks.Create(MarkKind.Check, InkColor.Blue);
        new SignatureStore(_folder).Save(new(signature, new RasterArtwork([1, 2, 3], 4, 5)));

        var loaded = new SignatureStore(_folder).Load();

        Assert.Equal(signature, loaded.Signature);
        Assert.Equal([1, 2, 3], Assert.IsType<RasterArtwork>(loaded.Initials).Png);
    }

    [Fact]
    public void Missing_or_damaged_file_means_no_signatures()
    {
        Assert.Equal(new SavedSignatures(), new SignatureStore(_folder).Load());

        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "signatures.json"), "{ broken");
        Assert.Equal(new SavedSignatures(), new SignatureStore(_folder).Load());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }
}
