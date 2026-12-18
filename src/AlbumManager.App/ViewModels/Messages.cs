using AlbumManager.Core.Imaging;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Persistence;
using AlbumManager.Imaging.Projects;

namespace AlbumManager.App.ViewModels;

/// <summary>Localized texts for errors and read problems, shared by the view models.</summary>
public static class Messages
{
    public static string ForOpenError(ILocalizer l, Exception e) => e switch
    {
        ProjectFileException { Error: ProjectFileError.NotFound } => l.Get("Error_ProjectNotFound"),
        ProjectFileException { Error: ProjectFileError.NewerVersion } => l.Get("Error_ProjectNewerVersion"),
        ProjectFileException { Error: ProjectFileError.Corrupt } p => l.Format("Error_ProjectCorrupt", p.Message),
        ProjectFileException p => l.Format("Error_ProjectUnreadable", p.Message),
        SourceFolderMissingException s => l.Format("Error_SourceFolderMissing", s.Folder),
        UnauthorizedAccessException => l.Format("Error_AccessDenied", e.Message),
        _ => l.Format("Error_Unexpected", e.Message),
    };

    public static string ForReadError(ILocalizer l, ImageReadError error) => error switch
    {
        ImageReadError.AccessDenied => l.Get("ReadError_AccessDenied"),
        ImageReadError.NotFound => l.Get("ReadError_NotFound"),
        ImageReadError.Unsupported => l.Get("ReadError_Unsupported"),
        _ => l.Get("ReadError_Corrupt"),
    };
}
