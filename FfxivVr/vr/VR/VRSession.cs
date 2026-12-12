using Dalamud.Game.Gui.NamePlate;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FfxivVr.game.PresetSystem;
using FfxivVr.network.TunnelSync;
using FfxivVr.vr.Eyes;
using FfxivVR;
using Silk.NET.Maths;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using CSRay = FFXIVClientStructs.FFXIV.Client.Graphics.Ray;

namespace FfxivVr.vr.VR;

public unsafe class VRSession(
    Logger logger,
    Configuration configuration,
    GameState gameState,
    GameModifier gameModifier,
    VRSystem vrSystem,
    VRSwapchains swapchains,
    Resources resources,
    VRShaders vrShaders,
    VRSpace vrSpace,
    VRCamera vrCamera,
    ResolutionManager resolutionManager,
    IRenderStrategy renderStrategy,
    VRActionService vrInput,
    FfxivVR.EventHandler eventHandler,
    FramePrediction framePrediction,
    InputManager inputManager,
    VRUI vrUI,
    GameClock gameClock,
    VRInputService vrInputService,
        DalamudRenderer dalamudRenderer,
    FirstPersonManager firstPersonManager,
    Debugging debugging,
    ITargetManager targetManager,
    NameplateModifier nameplateModifier,
    PoseSync poseSync,
    SyncSkeletonModifier syncSkeletonModifier,
    HeadReference headReference,
    BoneSyncClient boneSync
)
{
    public void Initialize()
    {
        dalamudRenderer.Initialize();
        vrSystem.Initialize();
        vrShaders.Initialize();
        var size = swapchains.Initialize();
        resolutionManager.ChangeResolution(size);
        resources.Initialize(size);
        vrSpace.Initialize();
        vrInput.Initialize();
        renderStrategy.Initialize(size);
    }

    public SessionEvent? PollEvents()
    {
        return eventHandler.PollEvents();
    }

    public bool OnPresentFrame()
    {
        return renderStrategy.OnPresentFrame();
    }

    public bool ShouldRerunGameLoop()
    {
        return renderStrategy.ShouldSecondRender();
    }

    public void ExecuteCommands(FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.ImmediateContext* context, int commandListId, Action executeOriginal)
    {
        renderStrategy.ExecuteCommands(context, commandListId, executeOriginal);
    }

    public void UpdateCamera(FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera* camera)
    {
        if (renderStrategy.VRSessionData is VRSessionData phase)
        {
            var centerView = vrCamera.ComputeCenterView(phase.Views[Eye.Left.ToIndex()], phase.Views[Eye.Right.ToIndex()]);
            firstPersonManager.UpdateRotation(centerView.Pose.Orientation.ToQuaternion().GetYaw());
        }
        renderStrategy.UpdateCamera(camera);
    }

    public void RecenterCamera()
    {
        vrSpace.RecenterCamera();
    }

    public void UpdateVisibility()
    {
        if (Conditions.Instance()->OccupiedInCutSceneEvent)
        {
            return;
        }
        gameModifier.HideHeadMesh();

        if (renderStrategy.VRSessionData is not VRSessionData phase)
        {
            return;
        }
        var gameCamera = phase.GetGameCamera(vrCamera.CreateGameCamera);
        if (gameCamera == null)
        {
            return;
        }

        var bodyTracked = configuration.BodyTracking && phase.VRInputData.HasBodyData();
        var c = vrCamera.ComputeCenterView(phase.Views[Eye.Left.ToIndex()], phase.Views[Eye.Right.ToIndex()]);
        var hmd = c.Pose.Orientation.ToQuaternion();
        var headYaw = firstPersonManager.IsFirstPerson
            ? gameCamera.GetYRotation()
            : (gameModifier.GetBodyYRotation() ?? gameCamera.GetYRotation());
        var applyHead = firstPersonManager.HeadFollowsHmd && !bodyTracked;

        var eyeCenter = (phase.Views[Eye.Left.ToIndex()].Pose.Position.ToVector3D() + phase.Views[Eye.Right.ToIndex()].Pose.Position.ToVector3D()) / 2 / configuration.WorldScale;

        //check agains preset
        bool Allow(params string[] bones) => PresetResolver.CurrentPreset == null || bones.Any(PresetResolver.CurrentPreset.Bones.Contains);

        if (applyHead)
        {
            headReference.Update(eyeCenter, configuration.CalibrateNeck);
        }
        if (applyHead && Allow("j_sebo_a", "j_sebo_b", "j_sebo_c") && PresetResolver.CurrentVMCPreset.BodyLean && headReference.Origin is { } origin)
        {
            gameModifier.LeanBody(eyeCenter, hmd, headYaw, origin);
        }
        if (EnableMotionTracking() && Allow("j_ude_a_l", "j_ude_a_r", "j_te_l", "j_te_r"))
        {
            var fp = firstPersonManager.IsFirstPerson;
            gameModifier.UpdateMotionControls(phase.VRInputData, vrSystem.RuntimeAdjustments,
                fp ? gameCamera.GetYRotation() : headYaw,
                fp ? Vector3D<float>.Zero : eyeCenter * configuration.WorldScale);
        }
        if (applyHead && Allow("j_kubi", "j_kao"))
        {
            gameModifier.RotateHead(hmd, headYaw);
        }

        if (TrackingAllowed() && poseSync.WantsLocalPose()
            && gameState.GetCharacterBase() is var cb && cb != null && cb->Skeleton != null)
        {
            var head = SyncSkeletonModifier.ComputeHeadRotation(
                cb->Skeleton->Transform.Rotation.ToQuaternion(), headYaw, hmd);
            var pose = syncSkeletonModifier.Capture(cb->Skeleton, SyncRegions.Arms | SyncRegions.Spine, head);
            if (pose != null) poseSync.PublishLocalPose(pose);
        }

    }

    public void UpdateFinalSkeleton()
    {
        try
        {
            boneSync.Capture();
            boneSync.ApplyRemote();
        }
        catch (Exception ex)
        {
            Plugin.EarlyLogger.Error(ex, "Deformer in Render-Hook failed.");
        }
    }

    private bool EnableMotionTracking()
    {
        if (debugging.AlwaysMotionControls) return true;
        if (!firstPersonManager.IsFirstPerson && !configuration.MotionTrackingInThirdPerson) return false;
        return !configuration.DisableMotionTrackingInCombat || !Conditions.Instance()->InCombat;
    }

    private bool TrackingAllowed()
    {
        return debugging.AlwaysMotionControls || !configuration.DisableMotionTrackingInCombat || !Conditions.Instance()->InCombat;
    }

    public void OnStartUI()
    {
        renderStrategy.OnStartUI();
    }

    public void OnStartUIRender(Eye? eye)
    {
        renderStrategy.OnStartUIRender(eye);
    }

    public float OnStartGameLoop()
    {
        var ticks = gameClock.MarkFrame();
        firstPersonManager.Update();
        resolutionManager.UpdateMouseCapture();
        return ticks;
    }

    public void PrepareFrame(float ticks)
    {
        logger.Trace("Starting cycle");
        long predictedTime;
        if (!configuration.AltFramePrediction)
        {
            predictedTime = framePrediction.GetPredictedFrameTime();
        }
        else
        {
            predictedTime = framePrediction.GetAltPredictedFrameTime() ?? framePrediction.GetPredictedFrameTime();
        }

        var views = vrSpace.LocateView(predictedTime);
        var localSpaceHeight = configuration.MatchFloorPosition ? vrSpace.GetLocalSpaceHeight(predictedTime) : null;
        var inputData = vrInputService.PollInput(predictedTime);
        VRCameraMode cameraType = vrCamera.GetVRCameraType(localSpaceHeight, configuration.BodyTracking && inputData.HasBodyData());
        if (firstPersonManager.ShowHead && PresetResolver.CurrentVMCPreset.LimitHeadCamera)
            cameraType.HeadCorrection = vrCamera.ComputeHeadCorrection(views[Eye.Left.ToIndex()], views[Eye.Right.ToIndex()]);
        vrUI.Update(views[0], ticks);

        renderStrategy.PrepareCameraPhase(views, inputData, cameraType);

        if (cameraType.ShouldLockCameraVerticalRotation)
        {
            gameModifier.ResetVerticalCameraRotation(0);
        }
    }


    public Point? ComputeMousePosition(Point point)
    {
        return resolutionManager.ComputeMousePosition(point);
    }

    public void OnNamePlateUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        gameModifier.OnNamePlateUpdate(context, handlers);
        if (renderStrategy.VRSessionData is VRSessionData data)
        {
            data.NameplateAnchors = nameplateModifier.Anchors;
        }
    }

    public void UpdateGamepad(PadDevice* padDevice)
    {
        if (renderStrategy.VRSessionData is VRSessionData phase)
        {
            var padDeviceExtended = PadDeviceExtended.FromPadDevice(padDevice);
            inputManager.UpdateGamepad(&padDevice->GamepadInputData, phase.VRInputData, padDeviceExtended->IsActive);
        }
    }

    public CSRay? GetTargetRay(FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera* sceneCamera, int mouseX, int mouseY)
    {
        logger.Trace("GetTargetRay");
        if (renderStrategy.VRSessionData is not VRSessionData phase)
        {
            return null;
        }
        var camera = gameState.GetCurrentCamera();
        if (camera == null || camera != sceneCamera)
        {
            return null;
        }
        if (phase.GetGameCamera(vrCamera.CreateGameCamera) is not GameCamera gameCamera)
        {
            return null;
        }
        var eyeCenter = (phase.Views[Eye.Left.ToIndex()].Pose.Position.ToVector3D() + phase.Views[Eye.Right.ToIndex()].Pose.Position.ToVector3D()) / 2 / configuration.WorldScale;
        var cursorPosition = vrUI.ViewportToWorld(vrUI.ScreenToViewport(mouseX, mouseY));
        var gameViewMatrix = phase.CameraMode.GetRotationMatrix(gameCamera) * Matrix4X4.CreateTranslation(phase.CameraMode.GetCameraPosition(gameCamera));
        var ray = Ray.Through(eyeCenter, cursorPosition).Transform(gameViewMatrix);
        return new CSRay(ray.Origin.ToVector3(), ray.Direction.ToVector3());
    }

    public Vector3D<float>? GetPlayerHeadLookAtTarget(GameObject* gameObject, int attachBoneIndex)
    {
        if (!gameModifier.IsHiddenHeadAttachBone(gameObject, attachBoneIndex))
        {
            return null;
        }
        if (renderStrategy.VRSessionData is not VRSessionData phase)
        {
            return null;
        }
        if (phase.GetGameCamera(vrCamera.CreateGameCamera) is not GameCamera gameCamera)
        {
            return null;
        }
        return vrCamera.ComputeHeadWorldPosition(phase.Views[Eye.Left.ToIndex()], phase.Views[Eye.Right.ToIndex()], phase.CameraMode, gameCamera);
    }

    public bool ShouldDrawGameObject(bool shouldDraw, GameObject* gameObject, Vector3D<float> cameraPosition, Vector3D<float> lookAtPosition)
    {
        if (gameState.IsInCutscene() || gameState.IsBetweenAreas())
        {
            return shouldDraw;
        }
        if (firstPersonManager.IsFirstPerson && configuration.HideBodyInFirstPerson)
        {
            if (gameState.IsPlayer(gameObject->EntityId))
            {
                return false;
            }
        }
        if (shouldDraw)
        {
            return true;
        }
        if ((IntPtr)gameObject == targetManager.Target?.Address || gameState.IsPlayer(gameObject->EntityId))
        {
            return true;
        }
        var asChar = gameObject->GetAsCharacter();
        if (asChar != null)
        {
            var parent = asChar->GetParentCharacter();
            if (parent != null)
            {
                if (gameState.getCharacterOrGpose() == parent)
                {
                    return true;
                }
            }
        }
        var radius = Math.Max(gameObject->GetRadius() + 1, 2);
        var cameraDistance = (gameObject->Position.ToVector3D() - cameraPosition).Length;
        var targetDistance = (gameObject->Position.ToVector3D() - lookAtPosition).Length;
        return cameraDistance < radius || targetDistance < radius;
    }

    public bool ShouldDisableCameraVerticalFly()
    {
        if (firstPersonManager.IsFirstPerson)
        {
            return configuration.DisableCameraDirectionFlying;
        }
        else
        {
            return configuration.DisableCameraDirectionFlyingThirdPerson;
        }
    }
}