using System;
using System.Collections.Generic;

namespace FfxivVr.config.PresetContainer;

[Serializable]
public class Preset
{
    [NonSerialized] internal string GUID = Guid.NewGuid().ToString();
    public string Name { get; set; } = "Neu";
    public HashSet<string> Bones { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
