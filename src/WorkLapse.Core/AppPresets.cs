using System.IO.Enumeration;

namespace WorkLapse.Core;

public static class AppPresets
{
    public static List<AppEntry> Create() =>
    [
        New("3D", "Blender", "blender.exe"),
        New("3D", "Houdini", "houdini.exe", "houdinifx.exe", "houdinicore.exe", "hindie.exe", "happrentice.exe"),
        New("3D", "ZBrush", "ZBrush.exe"),
        New("3D", "Maya", "maya.exe"),
        New("3D", "Cinema 4D", "Cinema 4D.exe"),
        New("3D", "3ds Max", "3dsmax.exe"),
        New("Texturing", "Substance Painter", "Adobe Substance 3D Painter.exe"),
        New("Texturing", "Substance Designer", "Adobe Substance 3D Designer.exe"),
        New("Video and VFX", "After Effects", "AfterFX.exe"),
        New("Video and VFX", "DaVinci Resolve", "Resolve.exe"),
        New("Video and VFX", "Premiere Pro", "Adobe Premiere Pro.exe"),
        New("Video and VFX", "Nuke", "Nuke*.exe"),
        New("2D", "Photoshop", "Photoshop.exe"),
        New("2D", "Illustrator", "Illustrator.exe"),
        New("2D", "Krita", "krita.exe"),
        New("2D", "Clip Studio Paint", "CLIPStudioPaint.exe"),
        New("2D", "Figma", "Figma.exe"),
        New("Game engines", "Unreal", "UnrealEditor.exe"),
        New("Game engines", "Godot", "Godot*.exe"),
        New("Game engines", "Unity", "Unity.exe"),
    ];

    static AppEntry New(string group, string name, params string[] exes) => new() { Group = group, Name = name, Exes = exes };

    public static bool IsMatch(AppEntry app, string exeName)
    {
        foreach (string pattern in app.Exes)
            if (FileSystemName.MatchesSimpleExpression(pattern, exeName, ignoreCase: true)) return true;
        return false;
    }

    /// <summary>The app's folder name inside a day.</summary>
    public static string FolderName(string app)
    {
        char[] name = app.Trim().ToCharArray();
        for (int i = 0; i < name.Length; i++)
            if (name[i] < 32 || "<>:\"/\\|?*".Contains(name[i])) name[i] = '-';
        string result = new string(name).TrimEnd('.', ' ');
        return result.Length == 0 ? "App" : result;
    }
}
