using System.Text.Json.Nodes;
using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Export;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Persistence;

namespace AlbumManager.Core.Tests.Persistence;

public sealed class ProjectFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("proj-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Source => Path.Combine(_root, "Photos 2026");

    private string FilePath => ProjectFile.DefaultPath(Source);

    internal static ProjectImage Image(string file, long size = 1000, int minute = 0) => new()
    {
        File = file,
        Identity = new FileIdentity(size, new DateTimeOffset(2026, 11, 2, 10, minute, 12, TimeSpan.Zero)),
        Metadata = new ImageMetadata { Format = "JPEG", StoredWidth = 4032, StoredHeight = 3024, Orientation = ExifOrientation.Rotate90 },
        Classification = new SourceClassification(SourceCategory.Camera, "camera-metadata"),
    };

    private Project Full() => new()
    {
        SourceFolder = Source,
        Settings = new ProjectSettings
        {
            Aspect = new(7, 5),
            SquareAsLandscape = false,
            DefaultFit = FitMode.PadTrim,
            DatePatterns = [new("Trip", @"^trip_(?<year>\d{4})")],
            ClockOffsets = new Dictionary<string, TimeSpan> { ["Canon EOS 600D"] = TimeSpan.FromMinutes(-61), ["Apple iPhone 13"] = TimeSpan.FromHours(2), ["Nikon D70"] = -new TimeSpan(2, 3, 15, 0) },
            Undated = UndatedPolicy.Exclude,
        },
        Images =
        [
            Image("IMG_1261.HEIC") with
            {
                Identity = new FileIdentity(2481234, new DateTimeOffset(2026, 11, 2, 10, 11, 12, TimeSpan.Zero), new string('a', 64)),
                Metadata = new ImageMetadata
                {
                    Format = "HEIC", StoredWidth = 4032, StoredHeight = 3024, Orientation = ExifOrientation.Rotate90,
                    Make = "Apple", Model = "iPhone 13", Software = "17.1",
                    DateTimeOriginal = CaptureDate.FromExif("2025:06:14 18:30:12", "+02:00"),
                    DateTimeDigitized = CaptureDate.FromExif("2025:06:14 18:30"),
                    DateTime = CaptureDate.FromExif("2025:06:15"),
                    XmpDateCreated = CaptureDate.FromIso("2025-06-14T18:30:12.5-05:30"),
                    IccProfileName = "Display P3", HasIccProfile = true, HasAlpha = true,
                },
                Analysis = new ImageAnalysis([new FaceBox(0.41, 0.22, 0.12, 0.16, 0.93, FaceSource.YuNet), new FaceBox(0.1, 0.2, 0.05, 0.07, 1, FaceSource.Windows)], new PerceptualHash(0xF0E1D2C3B4A59687)),
                Edits = new ImageEdits { Rotation = 270, Fit = FitMode.Pad, Crop = new CropRect(10, 20, 300, 450), Date = CaptureDate.FromExif("2020:01:01"), Name = "Nyári kép", Excluded = true },
            },
            Image("received_1.jpeg") with { Status = ImageStatus.Removed, Analysis = new ImageAnalysis([], null) },
            Image("sub/Képernyőkép.png") with { Status = ImageStatus.Unreadable, Error = ImageReadError.Corrupt, ErrorMessage = "truncated", Metadata = null, Classification = null },
        ],
    };

    [Fact]
    public void Save_and_load_keep_everything()
    {
        var project = Full();

        ProjectFile.Save(project, FilePath);
        var loaded = ProjectFile.Load(FilePath);

        Assert.Equal(ProjectFile.Serialize(project, FilePath), ProjectFile.Serialize(loaded, FilePath));
        Assert.Equal(Source, loaded.SourceFolder);
        var image = loaded.Images[0];
        Assert.Equal(project.Images[0].Metadata!.XmpDateCreated, image.Metadata!.XmpDateCreated);
        Assert.Equal(project.Images[0].Edits.Date, image.Edits.Date);
        Assert.Equal(project.Images[0].Analysis!.Faces, image.Analysis!.Faces);
        Assert.Equal(project.Images[0].Identity, image.Identity);
        Assert.Equal(TimeSpan.FromMinutes(-61), loaded.Settings.ClockOffsets["canon eos 600d"]);
        Assert.Equal(-new TimeSpan(2, 3, 15, 0), loaded.Settings.ClockOffsets["Nikon D70"]);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void The_export_profile_is_saved_and_drives_the_crops_and_the_resolution_warning()
    {
        var profile = ExportPresets.BuiltIn[1] with { Name = "Lab", Dpi = 254, Format = OutputFormat.KeepPng, PadColor = "#FFFFFF", StripGps = true };
        var project = new Project { SourceFolder = Source, Settings = ProjectSettings.Default.WithExport(profile), Images = [Image("a.jpg")] };

        ProjectFile.Save(project, FilePath);
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!;
        var loaded = ProjectFile.Load(FilePath);

        Assert.Equal("Lab", (string)json["settings"]!["export"]!["name"]!);
        Assert.Equal(profile, loaded.Settings.Export);
        Assert.Equal((new AspectRatio(7, 5), profile.MinimumPixels), (loaded.Settings.Aspect, loaded.Settings.MinimumPixels!.Value));
    }

    [Fact]
    public void The_output_folder_is_stored_relative_to_the_project_file()
    {
        string output = Path.Combine(_root, "Prints");
        var project = new Project { SourceFolder = Source, Settings = new ProjectSettings { OutputFolder = output }, Images = [Image("a.jpg")] };

        ProjectFile.Save(project, FilePath);
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!;

        Assert.Equal("../../Prints", (string)json["settings"]!["outputFolder"]!);
        Assert.Equal(output, ProjectFile.Load(FilePath).Settings.OutputFolder);
        ProjectFile.Save(project with { Settings = new ProjectSettings() }, FilePath);
        Assert.Null(JsonNode.Parse(File.ReadAllText(FilePath))!["settings"]!["outputFolder"]);
    }

    [Fact]
    public void A_file_without_a_profile_gets_the_default_with_its_own_ratio()
    {
        ProjectFile.Save(new Project { SourceFolder = Source, Images = [Image("a.jpg")] }, FilePath);
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!;
        json["settings"]!.AsObject().Remove("export");
        json["settings"]!["aspect"] = new JsonArray(4, 3);
        File.WriteAllText(FilePath, json.ToJsonString());

        var loaded = ProjectFile.Load(FilePath).Settings;

        Assert.Equal((new AspectRatio(4, 3), "4:3"), (loaded.Export.Aspect, loaded.Export.Name));
        Assert.Equal(new AspectRatio(4, 3), loaded.Aspect);
        Assert.Equal(ProjectSettings.DefaultMinimumPixels, loaded.MinimumPixels);
    }

    [Fact]
    public void The_file_is_readable_json_with_relative_source_and_no_defaults()
    {
        var project = new Project { SourceFolder = Source, Images = [Image("a.jpg")] };

        ProjectFile.Save(project, FilePath);
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!;

        Assert.Equal(1, (int)json["schemaVersion"]!);
        Assert.Equal("..", (string)json["sourceFolder"]!);
        Assert.Equal("landscape", (string)json["settings"]!["squareOrientation"]!);
        Assert.Equal("crop", (string)json["settings"]!["defaultFit"]!);
        var image = json["images"]![0]!;
        Assert.Equal("present", (string)image["status"]!);
        Assert.Null(image["edits"]);       // automatic: nothing stored
        Assert.Null(image["analysis"]);
        Assert.Null(image["error"]);
        Assert.Equal("2026-11-02T10:00:12+00:00", (string)image["identity"]!["modified"]!);
    }

    [Fact]
    public void A_project_file_elsewhere_stores_the_way_to_the_photos()
    {
        string elsewhere = Path.Combine(_root, "projects", "mum.albumproj");

        ProjectFile.Save(new Project { SourceFolder = Source }, elsewhere);

        Assert.Equal("../Photos 2026", (string)JsonNode.Parse(File.ReadAllText(elsewhere))!["sourceFolder"]!);
        Assert.Equal(Source, ProjectFile.Load(elsewhere).SourceFolder);
    }

    [Fact]
    public void Moving_folder_and_project_together_keeps_the_link()
    {
        ProjectFile.Save(new Project { SourceFolder = Source }, FilePath);
        string moved = Path.Combine(_root, "moved");
        Directory.CreateDirectory(Path.Combine(moved, "_album-manager"));
        File.Copy(FilePath, Path.Combine(moved, "_album-manager", "x.albumproj"));

        Assert.Equal(moved, ProjectFile.Load(Path.Combine(moved, "_album-manager", "x.albumproj")).SourceFolder);
    }

    [Fact]
    public void Default_path_is_in_the_project_subfolder() =>
        Assert.Equal(Path.Combine(Source, "_album-manager", "Photos 2026.albumproj"), ProjectFile.DefaultPath(Source + Path.DirectorySeparatorChar));

    [Fact]
    public void Minimal_hand_written_file_loads_with_defaults()
    {
        var project = ProjectFile.Parse("""{ "schemaVersion": 1, "sourceFolder": "C:/Photos", "images": [ { "file": "a.jpg", "identity": { "size": 5, "modified": "2026-01-01T00:00:00Z" } } ] }""", @"D:\p\x.albumproj");

        Assert.Equal(@"C:\Photos", project.SourceFolder);
        Assert.Equal(ProjectSettings.Default.Aspect, project.Settings.Aspect);
        var image = Assert.Single(project.Images);
        Assert.Equal((ImageStatus.Present, true, true), (image.Status, image.Edits.IsNone, image.NeedsAnalysis));
    }

    [Fact]
    public void Unknown_properties_are_ignored_and_duplicates_keep_the_first()
    {
        var project = ProjectFile.Parse("""
            { "schemaVersion": 1, "sourceFolder": ".", "comment": "hand edited",
              "images": [
                { "file": "A.jpg", "identity": { "size": 1, "modified": "2026-01-01T00:00:00Z" }, "edits": { "rotation": 450, "crop": [0, 0, 0, 10] } },
                { "file": "a.jpg", "identity": { "size": 2, "modified": "2026-01-01T00:00:00Z" } } ] }
            """, @"D:\p\x.albumproj");

        var image = Assert.Single(project.Images);
        Assert.Equal((1L, 90, (CropRect?)null), (image.Identity.Size, image.Edits.Rotation, image.Edits.Crop));
    }

    [Theory]
    [InlineData("", ProjectFileError.Corrupt)]
    [InlineData("[1, 2]", ProjectFileError.Corrupt)]
    [InlineData("""{ "images": [] }""", ProjectFileError.Corrupt)]
    [InlineData("""{ "schemaVersion": "one" }""", ProjectFileError.Corrupt)]
    [InlineData("""{ "schemaVersion": 99, "sourceFolder": "." }""", ProjectFileError.NewerVersion)]
    [InlineData("""{ "schemaVersion": 1 }""", ProjectFileError.Corrupt)]
    [InlineData("""{ "schemaVersion": 1, "sourceFolder": ".", "images": [ { "file": "a.jpg" } ] }""", ProjectFileError.Corrupt)]
    [InlineData("""{ "schemaVersion": 1, "sourceFolder": ".", "images": [ { "file": "a.jpg", "identity": { "size": 1, "modified": "2026-01-01T00:00:00Z" }, "status": "gone" } ] }""", ProjectFileError.Corrupt)]
    [InlineData("""{ "schemaVersion": 1, "sourceFolder": ".", "images": [ { "file": "a.jpg", "identity": { "size": 1, "modified": "2026-01-01T00:00:00Z" }, "edits": { "date": "yesterday" } } ] }""", ProjectFileError.Corrupt)]
    [InlineData("""{ "schemaVersion": 1, "sourceFolder": ".", "settings": { "aspect": [2, 3] } }""", ProjectFileError.Corrupt)]
    [InlineData("""{ "schemaVersion": 1, "sourceFolder": ".", "settings": { "clockOffsets": { "x": "soon" } } }""", ProjectFileError.Corrupt)]
    public void Bad_files_give_a_reason(string json, ProjectFileError error) =>
        Assert.Equal(error, Assert.Throws<ProjectFileException>(() => ProjectFile.Parse(json, @"D:\p\x.albumproj")).Error);

    [Fact]
    public void Missing_file_is_reported_as_not_found() =>
        Assert.Equal(ProjectFileError.NotFound, Assert.Throws<ProjectFileException>(() => ProjectFile.Load(Path.Combine(_root, "none.albumproj"))).Error);

    [Fact]
    public void Saving_again_replaces_the_file()
    {
        ProjectFile.Save(new Project { SourceFolder = Source, Images = [Image("a.jpg"), Image("b.jpg")] }, FilePath);
        ProjectFile.Save(new Project { SourceFolder = Source, Images = [Image("a.jpg")] }, FilePath);

        Assert.Single(ProjectFile.Load(FilePath).Images);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!));
    }

    [Fact]
    public void Migrations_run_step_by_step()
    {
        // A pretend schema history: v1 stored "state", v2 renamed it to "status", v3 is current.
        var steps = new Dictionary<int, Func<JsonObject, JsonObject>>
        {
            [1] = root =>
            {
                foreach (var image in root["images"]!.AsArray())
                {
                    image!["status"] = image["state"]!.DeepClone();
                    image.AsObject().Remove("state");
                }
                return root;
            },
            [2] = root =>
            {
                root["migratedTwice"] = true;
                return root;
            },
        };
        var old = JsonNode.Parse("""{ "schemaVersion": 1, "images": [ { "state": "removed" } ] }""")!.AsObject();

        var upgraded = ProjectMigrations.Upgrade(old, steps, target: 3);

        Assert.Equal((3, "removed", true), ((int)upgraded["schemaVersion"]!, (string)upgraded["images"]![0]!["status"]!, (bool)upgraded["migratedTwice"]!));
        Assert.Equal(ProjectFileError.Corrupt, Assert.Throws<ProjectFileException>(() => ProjectMigrations.Upgrade(JsonNode.Parse("""{ "schemaVersion": 1 }""")!.AsObject(), new Dictionary<int, Func<JsonObject, JsonObject>>(), 2)).Error);
    }

    [Fact]
    public void Every_shipped_migration_leads_to_the_current_version()
    {
        for (int v = 1; v < ProjectMigrations.CurrentVersion; v++)
        {
            Assert.True(ProjectMigrations.Steps.ContainsKey(v), $"no migration from schema version {v}");
        }
    }

    [Fact]
    public void Settings_compile_to_naming_settings_and_skip_bad_patterns()
    {
        var settings = Full().Settings with { DatePatterns = [new("Trip", @"^trip_(?<year>\d{4})(?<month>\d\d)(?<day>\d\d)"), new("Broken", "([")] };

        var naming = settings.ToNamingSettings(out var invalid);

        Assert.Equal("Trip", Assert.Single(naming.UserPatterns).Name);
        Assert.Equal("Broken", Assert.Single(invalid).Name);
        Assert.Equal(UndatedPolicy.Exclude, naming.Undated);
        Assert.Equal(new(7, 5), settings.ToCropSettings().Aspect);
    }
}
