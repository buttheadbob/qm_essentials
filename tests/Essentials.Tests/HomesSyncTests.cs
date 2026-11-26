using System;
using System.Text.Json;
using EssentialsQuasar.Services;
using Xunit;

namespace Essentials.Tests;

public sealed class HomesSyncTests : IDisposable
{
    private readonly string path = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(),
        "essentials-homes-" + Guid.NewGuid() + ".json"
    );

    public void Dispose()
    {
        if (System.IO.File.Exists(path))
            System.IO.File.Delete(path);
        foreach (string damaged in System.IO.Directory.GetFiles(
            System.IO.Path.GetDirectoryName(path)!,
            System.IO.Path.GetFileName(path) + ".bad.*"
        ))
            System.IO.File.Delete(damaged);
    }

    private EssentialsHomesSync NewSync() => new EssentialsHomesSync(path);

    private static JsonElement Export(string homesJson, string deletedJson = "[]")
    {
        using JsonDocument homes = JsonDocument.Parse(homesJson);
        using JsonDocument deleted = JsonDocument.Parse(deletedJson);
        return JsonSerializer.SerializeToElement(
            new
            {
                homes = homes.RootElement.Clone(),
                deleted = deleted.RootElement.Clone(),
            }
        );
    }

    [Fact]
    public void Homes_are_merged_by_newest_timestamp()
    {
        EssentialsHomesSync sync = NewSync();

        Assert.True(
            sync.Merge(
                Export(
                    """
                    [{"steamId":"1","name":"Base","position":[1,2,3],"updatedUtc":"2026-01-01T10:00:00Z"}]
                    """
                )
            )
        );
        Assert.Equal(1, sync.HomeCount);

        // An older copy does not overwrite the newer one.
        Assert.False(
            sync.Merge(
                Export(
                    """
                    [{"steamId":"1","name":"Base","position":[9,9,9],"updatedUtc":"2026-01-01T09:00:00Z"}]
                    """
                )
            )
        );

        // A newer copy does.
        Assert.True(
            sync.Merge(
                Export(
                    """
                    [{"steamId":"1","name":"Base","position":[4,5,6],"updatedUtc":"2026-01-01T11:00:00Z"}]
                    """
                )
            )
        );
    }

    [Fact]
    public void A_tombstone_removes_a_home_and_a_newer_add_brings_it_back()
    {
        EssentialsHomesSync sync = NewSync();
        sync.Merge(
            Export(
                """
                [{"steamId":"1","name":"Base","position":[1,2,3],"updatedUtc":"2026-01-01T10:00:00Z"}]
                """
            )
        );

        sync.Merge(
            Export(
                "[]",
                """
                [{"steamId":"1","name":"Base","removedUtc":"2026-01-01T11:00:00Z"}]
                """
            )
        );
        Assert.Equal(0, sync.HomeCount);
        Assert.Equal(1, sync.DeletedCount);

        sync.Merge(
            Export(
                """
                [{"steamId":"1","name":"Base","position":[7,8,9],"updatedUtc":"2026-01-01T12:00:00Z"}]
                """
            )
        );
        Assert.Equal(1, sync.HomeCount);
        Assert.Equal(0, sync.DeletedCount);
    }

    [Fact]
    public void A_stale_export_does_not_resurrect_a_deleted_home()
    {
        EssentialsHomesSync sync = NewSync();
        sync.Merge(
            Export(
                """
                [{"steamId":"1","name":"Base","position":[1,2,3],"updatedUtc":"2026-01-01T10:00:00Z"}]
                """
            )
        );
        sync.Merge(
            Export(
                "[]",
                """
                [{"steamId":"1","name":"Base","removedUtc":"2026-01-01T11:00:00Z"}]
                """
            )
        );

        sync.Merge(
            Export(
                """
                [{"steamId":"1","name":"Base","position":[1,2,3],"updatedUtc":"2026-01-01T10:00:00Z"}]
                """
            )
        );

        Assert.Equal(0, sync.HomeCount);
        Assert.Equal(1, sync.DeletedCount);
    }

    [Fact]
    public void The_central_copy_survives_a_reload()
    {
        EssentialsHomesSync first = NewSync();
        first.Merge(
            Export(
                """
                [{"steamId":"1","name":"Base","position":[1,2,3],"updatedUtc":"2026-01-01T10:00:00Z"}]
                """
            )
        );
        Assert.True(first.Save());

        EssentialsHomesSync second = NewSync();
        Assert.Equal(1, second.HomeCount);
    }

    [Fact]
    public void A_corrupt_central_file_is_moved_aside_and_can_be_replaced()
    {
        WriteText(path, "{ this is not json");
        EssentialsHomesSync sync = NewSync();

        Assert.False(System.IO.File.Exists(path));
        Assert.NotEmpty(
            System.IO.Directory.GetFiles(
                System.IO.Path.GetDirectoryName(path)!,
                System.IO.Path.GetFileName(path) + ".bad.*"
            )
        );
        Assert.False(string.IsNullOrWhiteSpace(sync.LoadWarning));
        Assert.True(sync.Save());
        Assert.True(System.IO.File.Exists(path));
        Assert.Null(sync.LoadWarning);
    }

    private static void WriteText(string file, string text)
    {
        using System.IO.FileStream stream = new(
            file,
            System.IO.FileMode.Create,
            System.IO.FileAccess.Write,
            System.IO.FileShare.Read
        );
        using System.IO.StreamWriter writer = new(stream);
        writer.Write(text);
    }
}
