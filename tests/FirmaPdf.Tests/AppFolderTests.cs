using FirmaPdf.Core.Storage;

namespace FirmaPdf.Tests;

public sealed class AppFolderTests : IDisposable
{
    private readonly string _parent = Directory.CreateTempSubdirectory("FirmaPdfTests").FullName;

    private string Current => Path.Combine(_parent, "FirmarPDF");

    private string Former => Path.Combine(_parent, "FirmaPDF");

    [Fact]
    public void A_new_user_gets_the_folder_with_the_current_name()
    {
        Assert.Equal(Current, AppFolder.In(_parent));
    }

    [Fact]
    public void What_was_saved_under_the_former_name_is_kept()
    {
        Directory.CreateDirectory(Former);
        File.WriteAllText(Path.Combine(Former, "signatures.dat"), "signature");

        var folder = AppFolder.In(_parent);

        Assert.Equal(Current, folder);
        Assert.Equal("signature", File.ReadAllText(Path.Combine(folder, "signatures.dat")));
        Assert.False(Directory.Exists(Former));
    }

    [Fact]
    public void The_former_folder_never_replaces_the_current_one()
    {
        Directory.CreateDirectory(Former);
        Directory.CreateDirectory(Current);
        File.WriteAllText(Path.Combine(Former, "signatures.dat"), "old");
        File.WriteAllText(Path.Combine(Current, "signatures.dat"), "new");

        Assert.Equal("new", File.ReadAllText(Path.Combine(AppFolder.In(_parent), "signatures.dat")));
        Assert.True(Directory.Exists(Former));
    }

    [Fact]
    public void The_former_folder_is_used_while_it_cannot_be_moved()
    {
        Directory.CreateDirectory(Former);
        var file = Path.Combine(Former, "signatures.dat");
        File.WriteAllText(file, "signature");
        using var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);

        Assert.Equal(Former, AppFolder.In(_parent));
    }

    public void Dispose() => Directory.Delete(_parent, recursive: true);
}
