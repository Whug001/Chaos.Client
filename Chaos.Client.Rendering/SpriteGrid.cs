#region
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>
///     Builds small pixel-art textures from text grids, one string per row, top to bottom. <c>'X'</c> is opaque white,
///     tinted at draw time. <c>'o'</c> is an opaque dark detail color chosen by the caller (the draw tint multiplies it
///     too). <c>'.'</c> is clear. Also holds the frames the Halloween and Thanksgiving effects draw.
/// </summary>
public static class SpriteGrid
{
    /// <summary>Bat frames, 19 px wide: wings up, level, down. Played 0, 1, 2, 1 per flap.</summary>
    public static IReadOnlyList<string[]> BatFrames { get; } =
    [
        [
            "X.................X",
            "XX...............XX",
            "XXX.............XXX",
            ".XXX....X.X....XXX.",
            "..XXXX..XXX..XXXX..",
            "...XXXXXXXXXXXXX...",
            ".......XXXXX.......",
            "........XXX........",
            ".........X........."
        ],
        [
            "........X.X........",
            "........XXX........",
            "XXX....XXXXX....XXX",
            "XXXXXXXXXXXXXXXXXXX",
            ".XXXXXXXXXXXXXXXXX.",
            "..X..X..XXX..X..X..",
            "........XXX........",
            ".........X........."
        ],
        [
            "........X.X........",
            "........XXX........",
            ".......XXXXX.......",
            "....XXXXXXXXXXX....",
            "..XXXXXX.XXX.XXXXX.",
            ".XXXX....XXX...XXXX",
            "XXX.......X......XX",
            "XX................X"
        ]
    ];

    /// <summary>Sheet-ghost frames, 11 x 13, differing only in the hem. <c>'o'</c> marks the eyes and mouth.</summary>
    public static IReadOnlyList<string[]> GhostFrames { get; } =
    [
        [
            "....XXX....",
            "..XXXXXXX..",
            ".XXXXXXXXX.",
            ".XXoXXXoXX.",
            ".XXoXXXoXX.",
            "XXXXXXXXXXX",
            "XXXXXoXXXXX",
            "XXXXXXXXXXX",
            "XXXXXXXXXXX",
            "XXXXXXXXXXX",
            "XXXXXXXXXXX",
            "XX.XXX.XXX.",
            "X...X...X.."
        ],
        [
            "....XXX....",
            "..XXXXXXX..",
            ".XXXXXXXXX.",
            ".XXoXXXoXX.",
            ".XXoXXXoXX.",
            "XXXXXXXXXXX",
            "XXXXXoXXXXX",
            "XXXXXXXXXXX",
            "XXXXXXXXXXX",
            "XXXXXXXXXXX",
            "XXXXXXXXXXX",
            ".XXX.XXX.XX",
            "..X...X...X"
        ]
    ];

    /// <summary>
    ///     Turkey feather body, 14 x 5. <c>'X'</c> takes the feather's color and <c>'o'</c> is the darker bars.
    /// </summary>
    public static string[] FeatherBody { get; } =
    [
        "...XXooXXoo...",
        "..XXXooXXooX..",
        "..XXXooXXooX..",
        "..XXXooXXooX..",
        "...XXooXXoo..."
    ];

    /// <summary>
    ///     Drawn over <see cref="FeatherBody" /> with the same transform: the bare quill on the left and the pale tip
    ///     on the right.
    /// </summary>
    public static string[] FeatherTip { get; } =
    [
        "..............",
        "............X.",
        "XX..........XX",
        "............X.",
        ".............."
    ];

    /// <summary>
    ///     Goose frames seen from above, 17 x 11, heading right: wings fully spread, then two steps of the downstroke.
    ///     Played 0, 1, 2, 1 per flap. <c>'o'</c> marks the tail, neck and head.
    /// </summary>
    public static IReadOnlyList<string[]> GooseFrames { get; } =
    [
        [
            "....XX...........",
            ".....XXXX........",
            ".....XXXXX.......",
            "......XXXXX......",
            "....XXXXXXX....o.",
            "ooXXXXXXXXXXooooo",
            "....XXXXXXX......",
            "......XXXXX......",
            ".....XXXXX.......",
            ".....XXXX........",
            "....XX..........."
        ],
        [
            ".................",
            ".....XX..........",
            ".....XXXXX.......",
            "......XXXXX......",
            "....XXXXXXX....o.",
            "ooXXXXXXXXXXooooo",
            "....XXXXXXX......",
            "......XXXXX......",
            ".....XXXXX.......",
            ".....XX..........",
            "................."
        ],
        [
            ".................",
            ".................",
            ".....XX..........",
            "......XXXXX......",
            "....XXXXXXX....o.",
            "ooXXXXXXXXXXooooo",
            "....XXXXXXX......",
            "......XXXXX......",
            ".....XX..........",
            ".................",
            "................."
        ]
    ];

    /// <summary>
    ///     Reindeer seen from above, running right, 16 x 9: body, neck and head, antlers branching out to each side and
    ///     legs reaching fore and aft. <c>'o'</c> is the harness strap trailing back to the pair behind. Played 0, 1.
    /// </summary>
    public static IReadOnlyList<string[]> ReindeerShadowFrames { get; } =
    [
        [
            "....X.......X...",
            ".....X.......X.X",
            ".....XXXXXXX..X.",
            "...XXXXXXXXXXXX.",
            "ooXXXXXXXXXXXXXX",
            "...XXXXXXXXXXXX.",
            ".....XXXXXXX..X.",
            ".....X.......X.X",
            "....X.......X..."
        ],
        [
            "......X...X.....",
            ".....X.....X...X",
            ".....XXXXXXX..X.",
            "...XXXXXXXXXXXX.",
            "ooXXXXXXXXXXXXXX",
            "...XXXXXXXXXXXX.",
            ".....XXXXXXX..X.",
            ".....X.....X...X",
            "......X...X....."
        ]
    ];

    /// <summary>
    ///     Santa's sleigh seen from above, heading right, 20 x 9: the body between two runners that curl up at the front,
    ///     and <c>'o'</c> the traces running forward to the team.
    /// </summary>
    public static string[] SleighShadow { get; } =
    [
        "...................X",
        "XXXXXXXXXXXXXXXXXX.X",
        "...XXXXXXXXXXXX.....",
        "..XXXXXXXXXXXXXX....",
        "..XXXXXXXXXXXXXXoooo",
        "..XXXXXXXXXXXXXX....",
        "...XXXXXXXXXXXX.....",
        "XXXXXXXXXXXXXXXXXX.X",
        "...................X"
    ];

    /// <summary>Wheat head, 14 x 3. <c>'X'</c> is the grain and <c>'o'</c> is the stalk.</summary>
    public static string[] WheatHead { get; } =
    [
        ".X.X.X.X......",
        "XXXXXXXXoooooo",
        ".X.X.X.X......"
    ];

    /// <summary>
    ///     The grid's pixels, row by row from the top. Throws <see cref="ArgumentException" /> for no rows, rows of
    ///     different or zero width, or a character other than X, o and dot.
    /// </summary>
    public static Color[] ToPixels(IReadOnlyList<string> rows, Color dark)
    {
        if (rows.Count == 0)
            throw new ArgumentException("A sprite needs at least one row.", nameof(rows));

        var width = rows[0].Length;

        if ((width == 0) || rows.Any(row => row.Length != width))
            throw new ArgumentException("Every sprite row must have the same, non-zero width.", nameof(rows));

        var detail = new Color(dark.R, dark.G, dark.B, (byte)255);
        var pixels = new Color[width * rows.Count];

        for (var y = 0; y < rows.Count; y++)
            for (var x = 0; x < width; x++)
                pixels[(y * width) + x] = rows[y][x] switch
                {
                    'X'       => Color.White,
                    'o'       => detail,
                    '.'       => Color.Transparent,
                    var other => throw new ArgumentException($"Unknown sprite character '{other}'.", nameof(rows))
                };

        return pixels;
    }

    /// <summary>Builds the grid as a texture. The caller owns and disposes it.</summary>
    public static Texture2D Build(GraphicsDevice device, IReadOnlyList<string> rows, Color dark)
    {
        var pixels = ToPixels(rows, dark);
        var texture = new Texture2D(device, rows[0].Length, rows.Count);
        texture.SetData(pixels);

        return texture;
    }
}
