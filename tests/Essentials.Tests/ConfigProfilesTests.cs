using System;
using System.Text.Json;
using EssentialsQuasar.Services;
using Xunit;

namespace Essentials.Tests;

public sealed class ConfigProfilesTests : IDisposable
{
    private readonly string path = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(),
        "essentials-profiles-" + Guid.NewGuid() + ".json"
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
        foreach (string temporary in System.IO.Directory.GetFiles(
            System.IO.Path.GetDirectoryName(path)!,
            System.IO.Path.GetFileName(path) + ".*.tmp"
        ))
            System.IO.File.Delete(temporary);
    }

    [Fact]
    public void Profiles_save_load_and_survive_a_reload()
    {
        EssentialsConfigProfiles profiles = new EssentialsConfigProfiles(path);
        profiles.Save("Main", JsonSerializer.SerializeToElement(new { Motd = "Hello" }));

        JsonElement? loaded = profiles.Load("Main");
        Assert.NotNull(loaded);
        Assert.Equal("Hello", loaded.Value.GetProperty("Motd").GetString());

        EssentialsConfigProfiles reloaded = new EssentialsConfigProfiles(path);
        Assert.Contains("Main", reloaded.Names);
        Assert.Equal("Hello", reloaded.Load("Main")!.Value.GetProperty("Motd").GetString());
    }

    [Fact]
    public void Saving_the_same_name_replaces_the_profile()
    {
        EssentialsConfigProfiles profiles = new EssentialsConfigProfiles(path);
        profiles.Save("Main", JsonSerializer.SerializeToElement(new { Motd = "One" }));
        profiles.Save("main", JsonSerializer.SerializeToElement(new { Motd = "Two" }));

        Assert.Single(profiles.Names);
        Assert.Equal("Two", profiles.Load("Main")!.Value.GetProperty("Motd").GetString());
    }

    [Fact]
    public void Deleting_a_profile_removes_it()
    {
        EssentialsConfigProfiles profiles = new EssentialsConfigProfiles(path);
        profiles.Save("Main", JsonSerializer.SerializeToElement(new { Motd = "Hello" }));

        Assert.True(profiles.Delete("Main"));
        Assert.Empty(profiles.Names);
        Assert.Null(profiles.Load("Main"));
    }

    [Fact]
    public void Saving_to_an_invalid_path_reports_failure_and_rolls_back()
    {
        string blocker = path + ".parent";
        WriteText(blocker, "not a directory");
        try
        {
            EssentialsConfigProfiles profiles = new EssentialsConfigProfiles(
                System.IO.Path.Combine(blocker, "profiles.json")
            );

            Assert.ThrowsAny<Exception>(() =>
                profiles.Save(
                    "Main",
                    JsonSerializer.SerializeToElement(new { Motd = "Hello" })
                )
            );
            Assert.Empty(profiles.Names);
        }
        finally
        {
            System.IO.File.Delete(blocker);
        }
    }

    [Fact]
    public void A_corrupt_profile_file_is_moved_aside_and_can_be_replaced()
    {
        WriteText(path, "{ this is not json");
        EssentialsConfigProfiles profiles = new EssentialsConfigProfiles(path);

        Assert.False(System.IO.File.Exists(path));
        Assert.NotEmpty(
            System.IO.Directory.GetFiles(
                System.IO.Path.GetDirectoryName(path)!,
                System.IO.Path.GetFileName(path) + ".bad.*"
            )
        );
        Assert.False(string.IsNullOrWhiteSpace(profiles.LoadWarning));

        profiles.Save("Main", JsonSerializer.SerializeToElement(new { Motd = "Hello" }));
        Assert.Contains("Main", profiles.Names);
        Assert.True(System.IO.File.Exists(path));
        Assert.NotEmpty(
            System.IO.Directory.GetFiles(
                System.IO.Path.GetDirectoryName(path)!,
                System.IO.Path.GetFileName(path) + ".bad.*"
            )
        );
        Assert.Null(profiles.LoadWarning);
    }

    private static void WriteText(string path, string text)
    {
        using System.IO.FileStream stream = new(
            path,
            System.IO.FileMode.Create,
            System.IO.FileAccess.Write,
            System.IO.FileShare.Read
        );
        using System.IO.StreamWriter writer = new(stream);
        writer.Write(text);
    }
}
