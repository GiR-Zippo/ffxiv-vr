using System;
using System.Collections.Generic;

namespace FfxivVr.config.PresetContainer;

public class PresetFolder
{
    [NonSerialized] internal string GUID = Guid.NewGuid().ToString();
    public string Name = "";
    public List<Preset> Presets = [];
    public List<VMCPreset> VMCPresets = [];
    public bool HiddenFromSelection = false;
}
