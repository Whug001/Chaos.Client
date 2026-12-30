#region
using System.Text;
using Chaos.Client.Data.Models;
#endregion

namespace Chaos.Client.Data.Repositories;

/// <summary>
///     Manages per-character config files (macros, chants, friends, family) stored in a subdirectory of DataPath named
///     after the character.
/// </summary>
public sealed class LocalPlayerSettingsRepository
{
    private const string FAMILY_LIST_FILE = "Familylist.cfg";
    private const string FRIEND_LIST_FILE = "Friendlist.cfg";
    private const string HOTBARS_FILE = "Hotbars.cfg";
    private const string LAYOUT_FILE = "Layout.cfg";
    private const string MACRO_FILE = "Macro.cfg";
    private const string SKILL_BOOK_FILE = "SkillBook.cfg";
    private const string SPELL_BOOK_FILE = "SpellBook.cfg";
    private string PlayerDirectory { get; set; } = null!;

    /// <summary>Detach the previous character before any packets for a new world arrive.</summary>
    public void ClearCharacter() => PlayerDirectory = null!;

    public string FamilyListPath => Path.Combine(PlayerDirectory, FAMILY_LIST_FILE);
    public string FriendListPath => Path.Combine(PlayerDirectory, FRIEND_LIST_FILE);

    /// <summary>What this character's hotbars hold. Positions live in <see cref="LayoutPath" /> with the other moveable UI.</summary>
    public string HotbarsPath => Path.Combine(PlayerDirectory, HOTBARS_FILE);

    // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
    public bool IsInitialized => PlayerDirectory is not null;
    public string MacroPath => Path.Combine(PlayerDirectory, MACRO_FILE);

    public string GetFilePath(string fileName) => Path.Combine(PlayerDirectory, fileName);

    /// <summary>
    ///     Where this character's moveable UI has been dragged to. Separate from <c>Darkages.cfg</c>, which is one
    ///     file for the whole install: two characters on one machine want their own arrangement.
    /// </summary>
    public string LayoutPath => Path.Combine(PlayerDirectory, LAYOUT_FILE);
    public string SkillBookPath => Path.Combine(PlayerDirectory, SKILL_BOOK_FILE);
    public string SpellBookPath => Path.Combine(PlayerDirectory, SPELL_BOOK_FILE);

    /// <summary>
    ///     Reads <c>Layout.cfg</c> into a key-value map. Same "Key : Value" shape as the other config files.
    ///     Missing or unreadable file gives an empty map, which reads as "never moved".
    /// </summary>
    private Dictionary<string, string> ReadLayout()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            if (!File.Exists(LayoutPath))
                return values;

            foreach (var line in File.ReadLines(LayoutPath))
            {
                var colonIndex = line.IndexOf(':');

                if (colonIndex < 0)
                    continue;

                values[line[..colonIndex]
                    .Trim()] = line[(colonIndex + 1)..]
                    .Trim();
            }
        } catch
        {
            //corrupt or locked -- treat as nothing saved rather than losing the session over a layout file
        }

        return values;
    }

    /// <summary>
    ///     Writes a layout map back out whole, after merging it over whatever is already on disk. Merging rather
    ///     than replacing so a control saving its own position cannot wipe another control's.
    /// </summary>
    private void WriteLayout(IReadOnlyDictionary<string, string> changes)
    {
        try
        {
            var values = ReadLayout();

            foreach (var (key, value) in changes)
                values[key] = value;

            File.WriteAllLines(LayoutPath, values.Select(pair => $"{pair.Key} : {pair.Value}"));
        } catch
        {
            //best effort -- don't crash on save failure
        }
    }

    /// <summary>
    ///     Where this character last dragged the group panel column to, if they ever did.
    /// </summary>
    public bool TryLoadGroupPanelPosition(out int x, out int y)
    {
        x = 0;
        y = 0;

        if (!IsInitialized)
            return false;

        var values = ReadLayout();

        return values.TryGetValue("GroupPanelX", out var rawX)
               && values.TryGetValue("GroupPanelY", out var rawY)
               && int.TryParse(rawX, out x)
               && int.TryParse(rawY, out y);
    }

    /// <summary>Remembers where the group panel column was dropped.</summary>
    public void SaveGroupPanelPosition(int x, int y)
    {
        if (!IsInitialized)
            return;

        WriteLayout(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GroupPanelX"] = x.ToString(),
                ["GroupPanelY"] = y.ToString()
            });
    }

    /// <summary>
    ///     Where this character last dragged hotbar <paramref name="bar" /> (0-based) to, if they ever did.
    /// </summary>
    public bool TryLoadHotbarPosition(int bar, out int x, out int y)
    {
        x = 0;
        y = 0;

        if (!IsInitialized)
            return false;

        var values = ReadLayout();

        return values.TryGetValue($"Hotbar{bar + 1}X", out var rawX)
               && values.TryGetValue($"Hotbar{bar + 1}Y", out var rawY)
               && int.TryParse(rawX, out x)
               && int.TryParse(rawY, out y);
    }

    /// <summary>Remembers where hotbar <paramref name="bar" /> (0-based) was dropped.</summary>
    public void SaveHotbarPosition(int bar, int x, int y)
    {
        if (!IsInitialized)
            return;

        WriteLayout(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [$"Hotbar{bar + 1}X"] = x.ToString(),
                [$"Hotbar{bar + 1}Y"] = y.ToString()
            });
    }

    /// <summary>
    ///     Set when this character's <c>Hotbars.cfg</c> exists but could not be read. Saving is then skipped for the rest of
    ///     the session: the empty bars in memory would otherwise be written over the slots still in the file.
    /// </summary>
    private bool HotbarsUnreadable;

    /// <summary>
    ///     The lines of this character's <c>Hotbars.cfg</c>: what each hotbar slot holds. Empty when there is no file yet or
    ///     it cannot be read; in the second case the file is also left alone by <see cref="SaveHotbarLines" />.
    /// </summary>
    public string[] LoadHotbarLines()
    {
        HotbarsUnreadable = false;

        if (!IsInitialized || !File.Exists(HotbarsPath))
            return [];

        try
        {
            return File.ReadAllLines(HotbarsPath);
        } catch
        {
            //locked or unreadable -- empty hotbars rather than losing the session over them
            HotbarsUnreadable = true;

            return [];
        }
    }

    /// <summary>Writes this character's <c>Hotbars.cfg</c> whole.</summary>
    public void SaveHotbarLines(IEnumerable<string> lines)
    {
        if (!IsInitialized || HotbarsUnreadable)
            return;

        try
        {
            File.WriteAllLines(HotbarsPath, lines);
        } catch
        {
            //best effort -- don't crash on save failure
        }
    }

    private void EnsureFileExists(string fileName)
    {
        var path = Path.Combine(PlayerDirectory, fileName);

        if (!File.Exists(path))
            File.Create(path)
                .Dispose();
    }

    /// <summary>
    ///     Initializes the repository for a specific character. Creates the directory and default config files if they don't
    ///     exist.
    /// </summary>
    public void Initialize(string characterName)
    {
        PlayerDirectory = Path.Combine(DataContext.DataPath, characterName);
        Directory.CreateDirectory(PlayerDirectory);

        EnsureFileExists(FAMILY_LIST_FILE);
        EnsureFileExists(FRIEND_LIST_FILE);
        EnsureFileExists(MACRO_FILE);
    }

    /// <summary>
    ///     Loads skill chant entries from a chant book config file.
    /// </summary>
    /// <remarks>
    ///     File format: LF-delimited, first line is a header, then repeating pairs of (skill name, "Skill:" + chant text).
    /// </remarks>
    private static List<SkillChantEntry> LoadChantBook(string path)
    {
        var entries = new List<SkillChantEntry>();

        if (!File.Exists(path))
            return entries;

        var lines = File.ReadAllText(path)
                        .Split('\n');

        //skip first line (header), then read pairs
        for (var i = 1; i < (lines.Length - 1); i += 2)
        {
            var name = lines[i]
                .TrimEnd('\r');

            var chantLine = lines[i + 1]
                .TrimEnd('\r');

            //strip "skill:" prefix
            if (chantLine.StartsWith("Skill:", StringComparison.Ordinal))
                chantLine = chantLine[6..];

            //trim leading space after colon if present
            if (chantLine.StartsWith(' '))
                chantLine = chantLine[1..];

            entries.Add(
                new SkillChantEntry
                {
                    Name = name,
                    Chant = chantLine
                });
        }

        return entries;
    }

    /// <summary>
    ///     Loads the family list from Familylist.cfg.
    /// </summary>
    public FamilyList LoadFamilyList()
    {
        var family = new FamilyList();
        var lines = File.ReadAllLines(FamilyListPath);

        if (lines.Length > 0)
            family.Mother = lines[0];

        if (lines.Length > 1)
            family.Father = lines[1];

        if (lines.Length > 2)
            family.Son1 = lines[2];

        if (lines.Length > 3)
            family.Son2 = lines[3];

        if (lines.Length > 4)
            family.Brother1 = lines[4];

        if (lines.Length > 5)
            family.Brother2 = lines[5];

        if (lines.Length > 6)
            family.Brother3 = lines[6];

        if (lines.Length > 7)
            family.Brother4 = lines[7];

        if (lines.Length > 8)
            family.Brother5 = lines[8];

        if (lines.Length > 9)
            family.Brother6 = lines[9];

        return family;
    }

    /// <summary>
    ///     Loads friend names from Friendlist.cfg. Returns the first 20 non-empty lines.
    /// </summary>
    public List<string> LoadFriendList()
        => File.ReadAllLines(FriendListPath)
               .Where(line => !string.IsNullOrWhiteSpace(line))
               .Take(20)
               .ToList();

    /// <summary>
    ///     Loads macro text from Macro.cfg. Returns a 10-element array of macro strings.
    /// </summary>
    public string[] LoadMacros()
    {
        //pre-fill with empties so a missing/partial file (or parse failure) can never propagate
        //null entries to UITextBox.Text — slot-hotkey dispatch reads MacroTextBoxes[i].Text.Length
        //and would NRE on first-launch otherwise.
        var macros = new string[10];
        Array.Fill(macros, string.Empty);

        try
        {
            if (!File.Exists(MacroPath))
                return macros;

            var lines = File.ReadAllLines(MacroPath);

            for (var i = 0; i < Math.Min(lines.Length, 10); i++)
            {
                var line = lines[i];

                //strip 'macron: ' prefix if present
                var colonIndex = line.IndexOf(':');

                if (colonIndex >= 0)
                    line = line[(colonIndex + 1)..]
                        .Trim();

                //strip surrounding double quotes
                if (line is ['"', _, ..] && (line[^1] == '"'))
                    line = line[1..^1];

                macros[i] = line;
            }
        } catch
        {
            //return whatever was parsed so far (remaining slots stay empty)
        }

        return macros;
    }

    public List<SkillChantEntry> LoadSkillChants() => LoadChantBook(SkillBookPath);

    /// <summary>
    ///     Loads spell chant entries from SpellBook.cfg.
    /// </summary>
    /// <remarks>
    ///     File format: LF-delimited, first line is a header, then repeating groups of (spell name, 10 "SpellN:" chant lines).
    /// </remarks>
    public List<SpellChantEntry> LoadSpellChants()
    {
        var entries = new List<SpellChantEntry>();

        if (!File.Exists(SpellBookPath))
            return entries;

        var lines = File.ReadAllText(SpellBookPath)
                        .Split('\n');

        //skip first line (header), then read groups of 11 (name + 10 chant lines)
        var i = 1;

        while (i < lines.Length)
        {
            var name = lines[i]
                .TrimEnd('\r');
            i++;

            if (string.IsNullOrEmpty(name))
                break;

            var entry = new SpellChantEntry
            {
                Name = name
            };

            for (var j = 0; (j < 10) && (i < lines.Length); j++, i++)
            {
                var chantLine = lines[i]
                    .TrimEnd('\r');

                //strip "spelln:" prefix
                var colonIndex = chantLine.IndexOf(':');

                if (colonIndex >= 0)
                    chantLine = chantLine[(colonIndex + 1)..];

                if (chantLine.StartsWith(' '))
                    chantLine = chantLine[1..];

                entry.Chants[j] = chantLine;
            }

            entries.Add(entry);
        }

        return entries;
    }

    /// <summary>
    ///     Saves skill chant entries to a chant book config file.
    /// </summary>
    private static void SaveChantBook(string path, List<SkillChantEntry> entries)
    {
        using var writer = new StreamWriter(path, false, Encoding.UTF8);
        writer.NewLine = "\n";

        writer.WriteLine("SkillbookUsed");

        foreach (var entry in entries)
        {
            writer.WriteLine(entry.Name);
            writer.WriteLine($"Skill:{entry.Chant}");
        }
    }

    /// <summary>
    ///     Saves the family list to Familylist.cfg.
    /// </summary>
    public void SaveFamilyList(FamilyList family)
    {
        //a visited world may not have sent the character yet: there is nowhere to save
        if (!IsInitialized)
            return;

        var lines = new[]
        {
            family.Mother,
            family.Father,
            family.Son1,
            family.Son2,
            family.Brother1,
            family.Brother2,
            family.Brother3,
            family.Brother4,
            family.Brother5,
            family.Brother6
        };

        File.WriteAllLines(FamilyListPath, lines);
    }

    /// <summary>
    ///     Saves friend names to Friendlist.cfg.
    /// </summary>
    public void SaveFriendList(List<string> names)
    {
        if (!IsInitialized)
            return;

        File.WriteAllLines(FriendListPath, names.Take(20));
    }

    /// <summary>
    ///     Saves macro text to Macro.cfg.
    /// </summary>
    public void SaveMacros(string[] macros)
    {
        if (!IsInitialized)
            return;

        var lines = new string[10];

        for (var i = 0; i < 10; i++)
        {
            var label = i < 9 ? $"Macro{i + 1}" : "Macro0";
            var value = i < macros.Length ? macros[i] : string.Empty;
            lines[i] = $"{label}: \"{value}\"";
        }

        File.WriteAllLines(MacroPath, lines);
    }

    public void SaveSkillChants(List<SkillChantEntry> entries)
    {
        if (!IsInitialized)
            return;

        SaveChantBook(SkillBookPath, entries);
    }

    /// <summary>
    ///     Saves spell chant entries to SpellBook.cfg.
    /// </summary>
    public void SaveSpellChants(List<SpellChantEntry> entries)
    {
        if (!IsInitialized)
            return;

        using var writer = new StreamWriter(SpellBookPath, false, Encoding.UTF8);
        writer.NewLine = "\n";

        writer.WriteLine("SpellbookUsed");

        foreach (var entry in entries)
        {
            writer.WriteLine(entry.Name);

            for (var i = 0; i < 10; i++)
                writer.WriteLine($"Spell{i}:{entry.Chants[i]}");
        }
    }
}