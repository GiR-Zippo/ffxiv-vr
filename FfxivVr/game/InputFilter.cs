using FfxivVr.vr.Hand;
using FfxivVr.vr.VR;
using Silk.NET.OpenXR;
using System.Collections.Generic;

namespace FfxivVR;

public static class InputFilter
{
    // Body-Joint -> Bone, plus Hand-Joint-Fallback und Seite (wie in BodySkeletonModifier)
    private static readonly (BodyJointFB J, string Bone, HandJointEXT? H, bool Left)[] Map =
    [
        (BodyJointFB.HipsFB, HumanBones.SpineA, null, false),
        (BodyJointFB.SpineMiddleFB, HumanBones.SpineB, null, false),
        (BodyJointFB.SpineUpperFB, HumanBones.SpineC, null, false),
        (BodyJointFB.NeckFB, HumanBones.Neck, null, false),
        (BodyJointFB.LeftScapulaFB, HumanBones.ShoulderLeft, null, true),
        (BodyJointFB.LeftArmUpperFB, HumanBones.ArmLeft, null, true),
        (BodyJointFB.LeftArmLowerFB, HumanBones.ForearmLeft, null, true),
        (BodyJointFB.LeftHandWristFB, HumanBones.HandLeft, HandJointEXT.PalmExt, true),
        (BodyJointFB.LeftHandLittleProximalFB, HumanBones.PinkyFingerLeftA, HandJointEXT.LittleProximalExt, true),
        (BodyJointFB.LeftHandLittleIntermediateFB, HumanBones.PinkyFingerLeftB, HandJointEXT.LittleIntermediateExt, true),
        (BodyJointFB.LeftHandRingProximalFB, HumanBones.RingFingerLeftA, HandJointEXT.RingProximalExt, true),
        (BodyJointFB.LeftHandRingIntermediateFB, HumanBones.RingFingerLeftB, HandJointEXT.RingIntermediateExt, true),
        (BodyJointFB.LeftHandMiddleProximalFB, HumanBones.MiddleFingerLeftA, HandJointEXT.MiddleProximalExt, true),
        (BodyJointFB.LeftHandMiddleIntermediateFB, HumanBones.MiddleFingerLeftB, HandJointEXT.MiddleIntermediateExt, true),
        (BodyJointFB.LeftHandIndexProximalFB, HumanBones.IndexFingerLeftA, HandJointEXT.IndexProximalExt, true),
        (BodyJointFB.LeftHandIndexIntermediateFB, HumanBones.IndexFingerLeftB, HandJointEXT.IndexIntermediateExt, true),
        (BodyJointFB.LeftHandThumbProximalFB, HumanBones.ThumbLeftA, HandJointEXT.ThumbProximalExt, true),
        (BodyJointFB.LeftHandThumbDistalFB, HumanBones.ThumbLeftB, HandJointEXT.ThumbDistalExt, true),
        (BodyJointFB.RightScapulaFB, HumanBones.ShoulderRight, null, false),
        (BodyJointFB.RightArmUpperFB, HumanBones.ArmRight, null, false),
        (BodyJointFB.RightArmLowerFB, HumanBones.ForearmRight, null, false),
        (BodyJointFB.RightHandWristFB, HumanBones.HandRight, HandJointEXT.PalmExt, false),
        (BodyJointFB.RightHandLittleProximalFB, HumanBones.PinkyFingerRightA, HandJointEXT.LittleProximalExt, false),
        (BodyJointFB.RightHandLittleIntermediateFB, HumanBones.PinkyFingerRightB, HandJointEXT.LittleIntermediateExt, false),
        (BodyJointFB.RightHandRingProximalFB, HumanBones.RingFingerRightA, HandJointEXT.RingProximalExt, false),
        (BodyJointFB.RightHandRingIntermediateFB, HumanBones.RingFingerRightB, HandJointEXT.RingIntermediateExt, false),
        (BodyJointFB.RightHandMiddleProximalFB, HumanBones.MiddleFingerRightA, HandJointEXT.MiddleProximalExt, false),
        (BodyJointFB.RightHandMiddleIntermediateFB, HumanBones.MiddleFingerRightB, HandJointEXT.MiddleIntermediateExt, false),
        (BodyJointFB.RightHandIndexProximalFB, HumanBones.IndexFingerRightA, HandJointEXT.IndexProximalExt, false),
        (BodyJointFB.RightHandIndexIntermediateFB, HumanBones.IndexFingerRightB, HandJointEXT.IndexIntermediateExt, false),
        (BodyJointFB.RightHandThumbProximalFB, HumanBones.ThumbRightA, HandJointEXT.ThumbProximalExt, false),
        (BodyJointFB.RightHandThumbDistalFB, HumanBones.ThumbRightB, HandJointEXT.ThumbDistalExt, false),
    ];

    public static VRInputData Apply(VRInputData d, HashSet<string>? allowed)
    {
        if (allowed == null) return d;
        bool Ok(string b) => allowed.Contains(b);

        var l = d.HandPose.LeftHand is { } lh ? (HandJointLocationEXT[])lh.Clone() : null;
        var r = d.HandPose.RightHand is { } rh ? (HandJointLocationEXT[])rh.Clone() : null;

        BodyJointLocationFB[]? body = d.BodyJoints is { } src ? (BodyJointLocationFB[])src.Clone() : null;

        foreach (var (j, bone, h, left) in Map)
        {
            if (Ok(bone)) continue;
            if (body != null) body[(int)j].LocationFlags = 0;
            var arr = left ? l : r;
            if (h is { } hj && arr != null) arr[(int)hj].LocationFlags = 0;
        }

        if (body == null)
        {
            if (!Ok(HumanBones.ArmLeft) && l != null) l[(int)HandJointEXT.WristExt].LocationFlags = 0;
            if (!Ok(HumanBones.ArmRight) && r != null) r[(int)HandJointEXT.WristExt].LocationFlags = 0;
        }

        /*BodyJointLocationFB[]? body = null;
        if (d.BodyJoints is { } src)
        {
            body = (BodyJointLocationFB[])src.Clone();
            foreach (var (j, bone, h, left) in Map)
            {
                if (Ok(bone)) continue;
                body[(int)j].LocationFlags = 0;
                var arr = left ? l : r;
                if (h is { } hj && arr != null) arr[(int)hj].LocationFlags = 0;
            }
        }
        else
        {
            // Hand-Tracking-Pfad: Seite komplett an/aus über den Arm-Bone
            if (!Ok(HumanBones.ArmLeft)) l = null;
            if (!Ok(HumanBones.ArmRight)) r = null;
        }*/

        var palm = new PalmPose(
            Ok(HumanBones.ArmLeft) ? d.PalmPose.LeftPalm : null,
            Ok(HumanBones.ArmRight) ? d.PalmPose.RightPalm : null);

        return new VRInputData(new HandPose(l, r, d.HandPose.IsFromController), palm, body, d.AimPose, d.VrActionsState);
    }
}