using System;
using System.Collections.Generic;

namespace FfxivVr.config;

[Serializable]
public sealed class ApplyRuleFolder
{
    [NonSerialized] internal string GUID = Guid.NewGuid().ToString();
    public string Name = "";
    public List<ApplyRule> Rules = [];
    public bool Enabled = true;
}