using System.Text;
using System.Text.Json;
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
    public void The_file_cannot_be_read_without_the_windows_user()
    {
        var signature = (VectorArtwork)Marks.Create(MarkKind.Check, InkColor.Blue);
        new SignatureStore(_folder).Save(new(signature));

        var file = Assert.Single(Directory.GetFiles(_folder));
        var content = Encoding.Latin1.GetString(File.ReadAllBytes(file));
        Assert.DoesNotContain(signature.PathData, content);
        Assert.DoesNotContain(nameof(SavedSignatures.Signature), content);
    }

    [Fact]
    public void Signatures_of_the_first_version_are_encrypted_and_the_old_file_disappears()
    {
        var signature = Marks.Create(MarkKind.Check, InkColor.Blue);
        SavePlain(new(signature));

        Assert.Equal(signature, new SignatureStore(_folder).Load().Signature);

        Assert.False(File.Exists(PlainPath));
        Assert.Equal(signature, new SignatureStore(_folder).Load().Signature);
    }

    [Theory]
    [InlineData(1, MarkKind.Cross)]
    [InlineData(-1, MarkKind.Check)]
    public void With_both_files_the_latest_wins_and_nothing_stays_unencrypted(int minutes, MarkKind expected)
    {
        new SignatureStore(_folder).Save(new(Marks.Create(MarkKind.Check, InkColor.Blue)));
        SavePlain(new(Marks.Create(MarkKind.Cross, InkColor.Blue)));
        File.SetLastWriteTimeUtc(PlainPath, DateTime.UtcNow.AddMinutes(minutes));

        Assert.Equal(Marks.Create(expected, InkColor.Blue), new SignatureStore(_folder).Load().Signature);
        Assert.False(File.Exists(PlainPath));
    }

    [Fact]
    public void An_old_signature_is_not_lost_if_it_cannot_be_encrypted()
    {
        var signature = Marks.Create(MarkKind.Check, InkColor.Blue);
        SavePlain(new(signature));
        // A folder in the place of the temporary file makes the save fail.
        Directory.CreateDirectory(Path.Combine(_folder, "signatures.dat.tmp"));

        Assert.Equal(signature, new SignatureStore(_folder).Load().Signature);
        Assert.True(File.Exists(PlainPath));
    }

    [Fact]
    public void Missing_or_damaged_file_means_no_signatures()
    {
        Assert.Equal(new SavedSignatures(), new SignatureStore(_folder).Load());

        Directory.CreateDirectory(_folder);
        File.WriteAllText(PlainPath, "{ broken");
        Assert.Equal(new SavedSignatures(), new SignatureStore(_folder).Load());

        File.WriteAllText(Path.Combine(_folder, "signatures.dat"), "not encrypted by this user");
        Assert.Equal(new SavedSignatures(), new SignatureStore(_folder).Load());
    }

    private string PlainPath => Path.Combine(_folder, "signatures.json");

    private void SavePlain(SavedSignatures signatures)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(PlainPath, JsonSerializer.Serialize(signatures));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }
}
