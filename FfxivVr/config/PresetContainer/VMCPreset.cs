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
        AltVMC =2,
    }

    public string Name { get; set; } = "New";
    public int FirstPersonStyleMode = (int)FirstPersonStyle.Default;


    public bool EnableVmcHead = false;
    public bool HeadFollowsHmd = false;
    public bool ShowHeadInFirstPerson = false;

    // EnableVmcHead
    public bool BodyLean = false;
    public float LeanTorsoLength = 0.45f;
    public float LeanAmount = 1f;

    // EnableVmcHead
    public bool LimitHeadCamera = true;
    public float HeadBackLimit = 0.1f;

    // FirstPersonStyleMode != FirstPersonStyle.Default
    public float VmcSideOffset = 0f;
    public float VmcUpOffset = 0.1f;
    public float VmcForwardOffset = 0.12f;
    public float VmcBodyYawLimit = 60f;
}
