using SkiaSharp;

namespace Good.Merge.Rendering;

/// <summary>Interface colors inside the canvases. Item and world art is never recolored.</summary>
public sealed record ScenePalette
{
    public required SKColor Frame { get; init; }

    public required SKColor FrameEdge { get; init; }

    public required SKColor Tile { get; init; }

    public required SKColor TileAlternate { get; init; }

    public required SKColor GeneratorTile { get; init; }

    public required SKColor SelectedTile { get; init; }

    public required SKColor Selection { get; init; }

    public required SKColor Hint { get; init; }

    public required SKColor Good { get; init; }

    public required SKColor Bad { get; init; }

    public required SKColor Ink { get; init; }

    public required SKColor Paper { get; init; }

    public required SKColor World { get; init; }

    public required SKColor WorldGlow { get; init; }

    public static ScenePalette Light { get; } = new()
    {
        Frame = SKColor.Parse("#A9C3A2"), FrameEdge = SKColor.Parse("#72977B"), Tile = SKColor.Parse("#E9EFDF"), TileAlternate = SKColor.Parse("#E3EBD7"),
        GeneratorTile = SKColor.Parse("#F6E1AE"), SelectedTile = SKColor.Parse("#FAE9C6"), Selection = SKColor.Parse("#A0651F"), Hint = SKColor.Parse("#426B4D"),
        Good = SKColor.Parse("#2F7A45"), Bad = SKColor.Parse("#A03939"), Ink = SKColor.Parse("#30483E"), Paper = SKColor.Parse("#FFFDF7"),
        World = SKColor.Parse("#DDE9D6"), WorldGlow = SKColor.Parse("#EEF5EA"),
    };

    public static ScenePalette Dark { get; } = new()
    {
        Frame = SKColor.Parse("#5E8163"), FrameEdge = SKColor.Parse("#91BC91"), Tile = SKColor.Parse("#3D5642"), TileAlternate = SKColor.Parse("#38503D"),
        GeneratorTile = SKColor.Parse("#7A6533"), SelectedTile = SKColor.Parse("#6B5A34"), Selection = SKColor.Parse("#F2C66D"), Hint = SKColor.Parse("#BFE3BF"),
        Good = SKColor.Parse("#7FD08F"), Bad = SKColor.Parse("#FF9A92"), Ink = SKColor.Parse("#ECF2E6"), Paper = SKColor.Parse("#263B30"),
        World = SKColor.Parse("#20372B"), WorldGlow = SKColor.Parse("#2F4C3C"),
    };

    public ScenePalette WithHighContrast(bool dark) => dark
        ? this with { Tile = SKColor.Parse("#16241C"), TileAlternate = SKColor.Parse("#16241C"), FrameEdge = SKColors.White, Selection = SKColor.Parse("#FFD34D"), Hint = SKColors.White, GeneratorTile = SKColor.Parse("#4A3A10") }
        : this with { Tile = SKColors.White, TileAlternate = SKColors.White, Frame = SKColor.Parse("#4F7558"), FrameEdge = SKColor.Parse("#1D3327"), Selection = SKColor.Parse("#7A3E00"), Hint = SKColor.Parse("#0F4A20"), GeneratorTile = SKColor.Parse("#FFE9A8") };
}
