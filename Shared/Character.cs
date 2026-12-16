using System.Collections.Generic;

namespace PluginShared;

/// <summary>A gem the character owns. Parent is the skill a support is socketed in.</summary>
public record OwnedGem(string Key, int Level, bool InInventory, string Parent = null);

/// <summary>Snapshot of the character. Null means: could not be read.</summary>
public class Character
{
    public string Name = "";
    public int Level = 1;
    public int FreePoints;
    public HashSet<string> Passives;
    public List<OwnedGem> Gems;
    public HashSet<string> SkillsWithKnownSupports = [];
}
