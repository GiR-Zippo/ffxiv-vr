using Dalamud.Game.Gui.NamePlate;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FfxivVr.game.PresetSystem;
using FfxivVr.vr.VMC;
using FfxivVr.vr.VR;
using Silk.NET.Maths;
using System;
using System.Collections.Generic;

namespace FfxivVR;

public unsafe class GameModifier(
    GameState gameState,
    NameplateModifier nameplateModifier,
    SkeletonModifier skeletonModifier,
    BodySkeletonModifier bodySkeletonModifier,
    HandTrackingSkeletonModifier handTrackingSkeletonModifier,
    ControllerTrackingSkeletonModifier controllerTrackingSkeletonModifier,
    Configuration configuration,
    FirstPersonManager firstPersonManager,
    VmcBodyReceiver vmcReceiver,
    VmcSkeletonModifier vmcSkeletonModifier
)
{
    public void HideHeadMesh()
    {
        if (gameState.IsInCutscene()) return;
        if (!firstPersonManager.IsFirstPerson) return;
        if(firstPersonManager.UseVmcStyle) return;
        if (firstPersonManager.ShowHead) return;

        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null) return;
        var skeleton = characterBase->Skeleton;
        skeletonModifier.HideHead(skeleton, Conditions.Instance()->Mounted);
    }

    private const int HeadAttachBoneIndex = 1;

    internal bool IsHiddenHeadAttachBone(GameObject* gameObject, int attachBoneIndex)
    {
        if (attachBoneIndex != HeadAttachBoneIndex || !firstPersonManager.IsFirstPerson || gameState.IsInCutscene())
        {
            return false;
        }
        if (firstPersonManager.ShowHead) return false;

        var characterBase = gameState.GetCharacterBase();
        return characterBase != null && (CharacterBase*)gameObject->DrawObject == characterBase;
    }


    // Test with Alte Roite mount
    // Stand on a slope with a mount
    public Matrix4X4<float>? GetCharacterPositionTransform()
    {
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null)
        {
            return null;
        }
        var character = gameState.getCharacterOrGpose();
        if (character == null)
        {
            return null;
        }
        var isDismounting = (character->Mount.Flags & 1) != 0;
        Matrix4X4<float> headTransforms;
        if (character->Mount.MountObject != null && character->Mount.MountObject->DrawObject != null && !isDismounting)
        {
            var mountPosition = character->Mount.MountObject->DrawObject->Position.ToVector3D();
            var mountTransform = skeletonModifier.GetMountTransform(character->Mount.MountObject) ?? Matrix4X4.CreateFromQuaternion(characterBase->DrawObject.Rotation.ToQuaternion());
            var worldTransform = MathFactory.CreateScaleRotationTranslationMatrix(characterBase->Scale.ToVector3D(), Quaternion<float>.Identity, mountPosition);
            headTransforms = mountTransform * worldTransform;
        }
        else
        {
            headTransforms = MathFactory.CreateScaleRotationTranslationMatrix(characterBase->Scale.ToVector3D(), characterBase->DrawObject.Rotation.ToQuaternion(), characterBase->Position.ToVector3D());
        }
        var actorModel = gameState.GetCharacterBaseExtended();
        var actorScale = Matrix4X4.CreateScale(actorModel->Height);
        var skeleton = characterBase->Skeleton;
        var headPosition = skeletonModifier.GetHeadPosition(skeleton);
        return actorScale * headTransforms;
    }

    internal Vector3D<float>? GetHeadOffset()
    {
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null)
        {
            return null;
        }
        var skeleton = characterBase->Skeleton;
        return skeletonModifier.GetHeadPosition(skeleton);
    }

    private static readonly Quaternion<float> DefaultNeckFix = MathFactory.YRotation(MathF.PI);

    internal void RotateHead(Quaternion<float> hmd, float cameraYRotation)
    {
        var cb = gameState.GetCharacterBase();
        if (cb == null) return;
        var skeleton = cb->Skeleton;
        var fix = configuration.NeckFix is { Length: 4 } n ? new Quaternion<float>(n[0], n[1], n[2], n[3]) : DefaultNeckFix;
        var calibrate = configuration.CalibrateNeck;
        configuration.CalibrateNeck = false;
        var rotation = MathFactory.YRotation(cameraYRotation) / skeleton->Transform.Rotation.ToQuaternion();
        if (skeletonModifier.RotateNeck(skeleton, hmd, rotation, fix, calibrate) is { } q)
        {
            configuration.NeckFix = [q.X, q.Y, q.Z, q.W];
            configuration.Save();
        }
    }

    internal void LeanBody(Vector3D<float> position, Quaternion<float> orientation, float cameraYRotation, Vector2D<float> origin)
    {
        var cb = gameState.GetCharacterBase();
        if (cb == null) return;
        var skeleton = cb->Skeleton;
        var yaw = orientation.GetYaw();
        var p = new Vector2D<float>(position.X, position.Z);
        var forward = new Vector2D<float>(-MathF.Sin(yaw), -MathF.Cos(yaw));
        var d = Vector2D.Dot(p - origin, forward);
        var angle = MathF.Asin(Math.Clamp(d / PresetResolver.CurrentVMCPreset.LeanTorsoLength, -0.9f, 0.9f)) * PresetResolver.CurrentVMCPreset.LeanAmount;
        var right = new Vector3D<float>(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
        skeletonModifier.LeanSpine(skeleton, MathFactory.YRotation(cameraYRotation) / skeleton->Transform.Rotation.ToQuaternion(), right, -angle);
    }

    internal float? GetBodyYRotation()
    {
        var c = gameState.getCharacterOrGpose();
        if (c == null) return null;
        return c->Rotation - System.MathF.PI;
    }

    internal void UpdateMotionControls(VRInputData vrInputData, RuntimeAdjustments runtimeAdjustments, float cameraYRotation, Vector3D<float> handOrigin)
    {
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null)
        {
            return;
        }
        var actorModel = gameState.GetCharacterBaseExtended();
        var skeleton = characterBase->Skeleton;
        var pose = SkeletonModifier.GetPose(skeleton);
        if (pose == null)
        {
            return;
        }
        if (skeletonModifier.GetSkeletonStructure(skeleton) is not { } structure)
        {
            return;
        }
        var skeletonRotation = MathFactory.YRotation(cameraYRotation) / skeleton->Transform.Rotation.ToQuaternion();
        if (skeletonModifier.GetHeadPosition(skeleton) is not { } head)
        {
            return;
        }

        if (configuration.BodyTracking && vrInputData.BodyJoints is { } bodyJoints)
        {
            bodySkeletonModifier.Apply(pose, structure, skeletonRotation, bodyJoints, vrInputData.HandPose);
        }
        else if (configuration.HandTracking && vrInputData.HandPose.HasData())
        {
            handTrackingSkeletonModifier.Apply(pose, structure, skeletonRotation, head, vrInputData.HandPose, runtimeAdjustments);
        }
        else if (configuration.ControllerTracking && vrInputData.PalmPose.HasData())
        {
            controllerTrackingSkeletonModifier.Apply(pose, structure, skeletonRotation, head, vrInputData.PalmPose, handOrigin);
        }
        var controllers = (configuration.HandTracking && vrInputData.HandPose.HasData()) || (configuration.ControllerTracking && vrInputData.PalmPose.HasData());
        if (configuration.VmcBody && !(configuration.BodyTracking && vrInputData.BodyJoints != null))
        {
            // beim Laufen und Reiten behält das Spiel die Beinanimation
            var legs = !Conditions.Instance()->Mounted && !FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMap.Instance()->IsPlayerMoving;
            vmcSkeletonModifier.Apply(pose, structure, vmcReceiver.CurrentSnapshot, !controllers, legs);
        }
    }

    internal void ResetVerticalCameraRotation(float rotation)
    {
        var camera = gameState.GetActiveCamera();
        if (camera != null)
        {
            camera->DirV = rotation;
        }
    }

    internal void OnNamePlateUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        nameplateModifier.UpdateVRNameplates(context, handlers);
    }

}