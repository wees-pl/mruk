namespace Mruk.Core;

public enum Skin { Kasztan, Ognik, Zjawa, Piksel }

/// <summary>What is known about each character. Their pictures are in Frames/{name}, made by art/{kasztan,ghosts}.</summary>
public static class Skins
{
    /// <summary>The whole picture at normal size, in points. The files have twice as many pixels, for sharp screens.</summary>
    public const double Width = 220, Height = 200;

    /// <summary>What the letters of the name stand for.</summary>
    public static string Meaning(Skin skin) => skin switch
    {
        Skin.Ognik => "Occasionally Grumpy, Nonetheless Incredibly Kind",
        Skin.Zjawa => "Zero Jumpscares, Awfully Well-mannered Apparition",
        Skin.Piksel => "Politely Indicates Killed Sessions, Errors, Loops",
        _ => "Kind, Attentive, Slightly Zany Tinkerer, Always Nearby",
    };

    /// <summary>The character at rest, without his shadow: what should touch an edge.</summary>
    public static Box Visible(Skin skin) => skin switch
    {
        Skin.Ognik => new(74, 36, 80, 123),
        Skin.Zjawa => new(68, 30, 82, 131),
        Skin.Piksel => new(50, 22, 118, 137),
        _ => new(34, 34, 152, 128),
    };

    /// <summary>How far he stretches to the sides in any open pose, so that nothing around him is in the way when he waves.</summary>
    public static (double Left, double Right) Reach(Skin skin) => skin switch
    {
        Skin.Ognik => (56, 170),
        Skin.Zjawa => (47, 179),
        Skin.Piksel => (33, 192),
        _ => (30, 193),
    };

    /// <summary>The embedded picture for a frame of <see cref="SkinPlayer"/>.</summary>
    public static string Picture(Skin skin, string frame) => $"{skin.ToString().ToLowerInvariant()}/{frame}.webp";
}
