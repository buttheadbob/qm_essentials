using System;
using System.IO;
using System.Linq;
using Essentials.Tests.Fakes;
using ServerPlugin.Features.Support;
using Xunit;

namespace Essentials.Tests;

/// <summary>
/// Bringing the Sens Essentials data files over: the known Steam ids are merged, never replaced, and the
/// exported grids are copied, never overwritten, and a second run changes nothing.
/// </summary>
public sealed class LegacyFileMigrationTests : IDisposable
{
    private readonly string root = Path.Combine(
        Path.GetTempPath(),
        "essentials-migrate-" + Guid.NewGuid().ToString("N")
    );

    private readonly CapturingLogger log = new CapturingLogger();

    public LegacyFileMigrationTests()
    {
        Directory.CreateDirectory(root);
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    private string PathOf(params string[] parts) => Path.Combine(new[] { root }.Concat(parts).ToArray());

    private string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? root);
        TestFiles.WriteAllTextAtomically(path, text);
        return path;
    }

    // ----- the pure merge --------------------------------------------------------------------

    [Fact]
    public void The_merge_is_the_union_with_the_current_ids_first()
    {
        var merged = LegacyFileMigration.MergeSteamIds(
            new[] { "3", "1" },
            new[] { "2", "1", "4" },
            out int added
        );

        Assert.Equal(new[] { "3", "1", "2", "4" }, merged.ToArray());
        Assert.Equal(2, added);
    }

    [Fact]
    public void The_merge_drops_lines_that_are_not_ids_and_ids_that_repeat()
    {
        var merged = LegacyFileMigration.MergeSteamIds(
            new[] { " 76561198000000001 ", "", "junk", "0", "76561198000000001" },
            new[] { "-5", "76561198000000002", " ", "76561198000000002" },
            out int added
        );

        Assert.Equal(new[] { "76561198000000001", "76561198000000002" }, merged.ToArray());
        Assert.Equal(1, added);
    }

    [Fact]
    public void Merging_the_result_again_adds_nothing()
    {
        var first = LegacyFileMigration.MergeSteamIds(new[] { "1", "2" }, new[] { "2", "3" }, out _);

        var second = LegacyFileMigration.MergeSteamIds(first, new[] { "2", "3" }, out int added);

        Assert.Equal(first, second);
        Assert.Equal(0, added);
    }

    [Fact]
    public void An_empty_side_is_fine()
    {
        Assert.Equal(new[] { "5" }, LegacyFileMigration.MergeSteamIds(null, new[] { "5" }, out int added).ToArray());
        Assert.Equal(1, added);
        Assert.Equal(new[] { "5" }, LegacyFileMigration.MergeSteamIds(new[] { "5" }, null, out added).ToArray());
        Assert.Equal(0, added);
    }

    // ----- the known ids file ----------------------------------------------------------------

    [Fact]
    public void The_sens_list_becomes_the_list_when_there_is_none_yet()
    {
        string source = Write(PathOf("SensEssentials", "SensEssentials.KnownSteamIds.txt"), "11\n22\n");
        string target = PathOf("Essentials", "Essentials.KnownSteamIds.txt");

        bool changed = LegacyFileMigration.MergeKnownIds(source, target, log);

        Assert.True(changed);
        Assert.Equal(new[] { "11", "22" }, File.ReadAllLines(target));
        Assert.Equal("11\n22\n", File.ReadAllText(source));
        Assert.Contains(log.Entries, entry => entry.Level == CapturingLogger.InfoLevel);
    }

    [Fact]
    public void The_two_lists_are_merged_and_the_sens_list_is_left_alone()
    {
        string source = Write(PathOf("SensEssentials", "SensEssentials.KnownSteamIds.txt"), "2\n3\n");
        string target = Write(PathOf("Essentials", "Essentials.KnownSteamIds.txt"), "1\n2\n");

        bool changed = LegacyFileMigration.MergeKnownIds(source, target, log);

        Assert.True(changed);
        Assert.Equal(new[] { "1", "2", "3" }, File.ReadAllLines(target));
        Assert.Equal("2\n3\n", File.ReadAllText(source));
        Assert.False(File.Exists(target + ".tmp"));
    }

    [Fact]
    public void A_second_run_changes_nothing()
    {
        string source = Write(PathOf("SensEssentials", "SensEssentials.KnownSteamIds.txt"), "2\n3\n");
        string target = Write(PathOf("Essentials", "Essentials.KnownSteamIds.txt"), "1\n");
        LegacyFileMigration.MergeKnownIds(source, target, log);
        string after = File.ReadAllText(target);
        log.Entries.Clear();

        bool changed = LegacyFileMigration.MergeKnownIds(source, target, log);

        Assert.False(changed);
        Assert.Equal(after, File.ReadAllText(target));
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void A_list_that_already_has_every_id_is_not_rewritten()
    {
        string source = Write(PathOf("SensEssentials", "SensEssentials.KnownSteamIds.txt"), "1\n");
        string target = Write(PathOf("Essentials", "Essentials.KnownSteamIds.txt"), "# a note\n1\n2\n");

        bool changed = LegacyFileMigration.MergeKnownIds(source, target, log);

        Assert.False(changed);
        Assert.Equal("# a note\n1\n2\n", File.ReadAllText(target));
    }

    [Fact]
    public void Without_a_sens_list_nothing_happens()
    {
        string target = PathOf("Essentials", "Essentials.KnownSteamIds.txt");

        Assert.False(LegacyFileMigration.MergeKnownIds(PathOf("SensEssentials", "none.txt"), target, log));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void A_sens_list_with_no_ids_does_not_create_an_empty_list()
    {
        string source = Write(PathOf("SensEssentials", "SensEssentials.KnownSteamIds.txt"), "\njunk\n");
        string target = PathOf("Essentials", "Essentials.KnownSteamIds.txt");

        Assert.False(LegacyFileMigration.MergeKnownIds(source, target, log));
        Assert.False(File.Exists(target));
    }

    // ----- the exported grids ------------------------------------------------------------------

    [Fact]
    public void The_exported_grids_are_copied_with_their_folders()
    {
        string sourceDirectory = PathOf("SensEssentials", "ExportedGrids");
        Write(Path.Combine(sourceDirectory, "ship.xml"), "<ship />");
        Write(Path.Combine(sourceDirectory, "stations", "base.xml"), "<base />");
        string targetDirectory = PathOf("Essentials", "ExportedGrids");

        int copied = LegacyFileMigration.CopyMissingFiles(sourceDirectory, targetDirectory, log);

        Assert.Equal(2, copied);
        Assert.Equal("<ship />", File.ReadAllText(Path.Combine(targetDirectory, "ship.xml")));
        Assert.Equal("<base />", File.ReadAllText(Path.Combine(targetDirectory, "stations", "base.xml")));
        Assert.True(File.Exists(Path.Combine(sourceDirectory, "ship.xml")));
        Assert.Empty(Directory.GetFiles(targetDirectory, "*.tmp", SearchOption.AllDirectories));
        Assert.Contains(log.Entries, entry => entry.Level == CapturingLogger.InfoLevel);
    }

    [Fact]
    public void A_grid_that_is_already_there_is_kept_and_a_second_run_copies_nothing()
    {
        string sourceDirectory = PathOf("SensEssentials", "ExportedGrids");
        Write(Path.Combine(sourceDirectory, "ship.xml"), "<old />");
        Write(Path.Combine(sourceDirectory, "new.xml"), "<new />");
        string targetDirectory = PathOf("Essentials", "ExportedGrids");
        Write(Path.Combine(targetDirectory, "ship.xml"), "<mine, and longer />");

        int first = LegacyFileMigration.CopyMissingFiles(sourceDirectory, targetDirectory, log);
        int second = LegacyFileMigration.CopyMissingFiles(sourceDirectory, targetDirectory, log);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal("<mine, and longer />", File.ReadAllText(Path.Combine(targetDirectory, "ship.xml")));
        Assert.Equal("<new />", File.ReadAllText(Path.Combine(targetDirectory, "new.xml")));
    }

    [Fact]
    public void Without_a_sens_folder_nothing_is_copied_and_nothing_is_created()
    {
        string targetDirectory = PathOf("Essentials", "ExportedGrids");

        int copied = LegacyFileMigration.CopyMissingFiles(PathOf("SensEssentials", "ExportedGrids"), targetDirectory, log);

        Assert.Equal(0, copied);
        Assert.False(Directory.Exists(targetDirectory));
    }
}
