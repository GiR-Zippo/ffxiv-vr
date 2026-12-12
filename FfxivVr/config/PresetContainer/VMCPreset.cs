using System;

namespace FfxivVr.config.PresetContainer;


[Serializable]
public class VMCPreset
{
    [NonSerialized] internal string GUID = Guid.NewGuid().ToString();

    public enum FirstPersonStyle
    {
        Default = 0,
        Vmc = 1,
    }
    public string Name { get; set; } = "Neu";

    public bool EnableVmcHead = false;
    public int FirstPersonStyleMode = (int)FirstPersonStyle.Default;
    public bool HeadFollowsHmd = false;
    public bool ShowHeadInFirstPerson = false;
    public bool BodyLean = false;

    public bool LimitHeadCamera = true;
    public float HeadBackLimit = 0.1f;

    public float VmcSideOffset = 0f;
    public float VmcUpOffset = 0.1f;
    public float VmcForwardOffset = 0.12f;
    public float VmcBodyYawLimit = 60f;
    public float LeanTorsoLength = 0.45f;
    public float LeanAmount = 1f;
}
