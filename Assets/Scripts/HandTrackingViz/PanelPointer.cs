using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace HandTrackingViz
{
    // ====================================================================
    // PanelPointer
    // --------------------------------------------------------------------
    // Input for the control panel, without the XR Interaction Toolkit. Two
    // ways to press a button, both live in both APKs:
    //
    //   POKE  — an index fingertip pushed through the panel plane. A press
    //           needs the finger to come from IN FRONT of the panel (at
    //           least ArmDepth toward the eye) and then reach the plane while
    //           over a button. Touching the plane anywhere disarms that hand
    //           until it is pulled back out, so a finger sliding sideways
    //           behind the panel, or pulled back out through it, never fires.
    //
    //   RAY   — a controller's aim ray hits the panel and the index trigger
    //           is pulled past TriggerPress (re-arms below TriggerRelease).
    //           The line and a cursor dot are drawn whenever the ray lands
    //           anywhere NEAR the panel (NearMarginUnits around the whole
    //           canvas), not only on a button, so the user can walk the aim
    //           onto the small gear. The ray picks the NEAREST visible button
    //           within RayMarginUnits, which forgives the hand jitter a 3 deg
    //           target at 0.4 m would otherwise demand.
    //
    //           Aim comes from the controller's OpenXR aim pose. Its legacy
    //           feature name is looked up per device (it is not a
    //           CommonUsage), and the grip pose — which points tens of
    //           degrees low on Touch controllers — is only a last resort.
    //           Which one is in use is logged once per device.
    //
    // The hand build has hand visualization on, the controller build off —
    // that only changes what is DRAWN. Hand tracking runs in both, so poke
    // works in both, and so does the ray whenever a controller is held.
    //
    // Frames: XR Hands joints and controller poses are in tracking space and
    // go through the XR Origin to world, as everywhere else in this project.
    // ====================================================================
    internal sealed class PanelPointer
    {
        private const float ArmDepth = 0.012f;      // m in front of the plane to arm a poke
        private const float TouchDepth = 0.004f;    // m in front of the plane that counts as touching
        private const float BehindLimit = 0.04f;    // m behind the plane still counted as a press
        private const float HoverDepth = 0.04f;     // m in front of the plane that highlights
        private const float PokeMarginUnits = 10f;  // 1 mm slack around buttons (keys sit 2 mm apart)
        private const float RayMaxDistance = 3f;
        private const float TriggerPress = 0.6f;
        private const float TriggerRelease = 0.3f;
        private const float RayWidth = 0.0015f;
        private const float RayMarginUnits = 80f;   // 8 mm of aim slack around a button
        private const float NearMarginUnits = 600f; // 6 cm around the canvas still shows the ray
        private const float CursorSize = 0.006f;

        // Same filter as ControllerSampler: hand-tracking interaction profiles
        // also register as HeldInHand|Controller and must not be taken for one.
        private const InputDeviceCharacteristics HeldController =
            InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.Controller;

        private readonly Transform trackingOrigin;
        private readonly bool[] pokeArmed = new bool[2];
        private readonly bool[] triggerHeld = new bool[2];
        private readonly LineRenderer[] rays = new LineRenderer[2];
        private readonly Transform[] cursors = new Transform[2];
        private readonly List<InputDevice> devices = new List<InputDevice>();
        private readonly List<InputFeatureUsage> usageScratch = new List<InputFeatureUsage>();

        // Aim-pose feature names resolved per device (keyed by device name).
        private sealed class AimUsages
        {
            public InputFeatureUsage<Vector3> position;
            public InputFeatureUsage<Quaternion> rotation;
            public bool hasAim;
        }
        private readonly Dictionary<string, AimUsages> aimByDevice = new Dictionary<string, AimUsages>();
        private readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
        private XRHandSubsystem handSubsystem;

        public PanelPointer(Transform trackingOrigin, Transform rayParent)
        {
            this.trackingOrigin = trackingOrigin;
            var mat = new Material(Shader.Find("Sprites/Default")) { color = new Color(1f, 1f, 1f, 0.8f) };
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject(i == 0 ? "PanelRay_Left" : "PanelRay_Right");
                go.transform.SetParent(rayParent, false);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.startWidth = RayWidth;
                line.endWidth = RayWidth * 0.5f;
                line.sharedMaterial = mat;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                rays[i] = line;

                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = i == 0 ? "PanelCursor_Left" : "PanelCursor_Right";
                Object.Destroy(dot.GetComponent<Collider>());
                dot.transform.SetParent(rayParent, false);
                dot.transform.localScale = Vector3.one * CursorSize;
                var renderer = dot.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                dot.SetActive(false);
                cursors[i] = dot.transform;
            }
        }

        /// <param name="plane">The panel canvas; its forward axis points away from the eye.</param>
        /// <param name="buttons">Candidates; hidden ones are skipped.</param>
        public void Update(RectTransform plane, IReadOnlyList<PanelButton> buttons)
        {
            for (int b = 0; b < buttons.Count; b++)
                buttons[b].SetHovered(false);

            UpdatePoke(0, plane, buttons);
            UpdatePoke(1, plane, buttons);
            UpdateRay(0, InputDeviceCharacteristics.Left, plane, buttons);
            UpdateRay(1, InputDeviceCharacteristics.Right, plane, buttons);
        }

        public void HideRays()
        {
            for (int i = 0; i < 2; i++) HideRay(i);
        }

        private void HideRay(int side)
        {
            rays[side].enabled = false;
            cursors[side].gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- poke

        private void UpdatePoke(int side, Transform plane, IReadOnlyList<PanelButton> buttons)
        {
            if (!TryGetIndexTip(side, out Vector3 tip))
            {
                pokeArmed[side] = false;
                return;
            }

            // Signed distance along the panel normal: negative = toward the eye.
            float depth = Vector3.Dot(tip - plane.position, plane.forward);

            if (depth < -ArmDepth)
            {
                pokeArmed[side] = true;
                if (depth > -HoverDepth)
                    Hit(buttons, tip, PokeMarginUnits)?.SetHovered(true);
                return;
            }

            if (depth > BehindLimit)
            {
                pokeArmed[side] = false;
                return;
            }

            // At or through the plane.
            PanelButton hit = Hit(buttons, tip, PokeMarginUnits);
            if (hit != null) hit.SetHovered(true);
            if (pokeArmed[side] && depth >= -TouchDepth)
            {
                pokeArmed[side] = false;
                hit?.Click();
            }
        }

        private bool TryGetIndexTip(int side, out Vector3 world)
        {
            world = default;
            if (handSubsystem == null || !handSubsystem.running)
            {
                handSubsystem = null;
                SubsystemManager.GetSubsystems(subsystems);
                foreach (var s in subsystems)
                    if (s.running) { handSubsystem = s; break; }
                if (handSubsystem == null) return false;
            }

            XRHand hand = side == 0 ? handSubsystem.leftHand : handSubsystem.rightHand;
            if (!hand.isTracked) return false;
            if (!hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose pose)) return false;

            world = trackingOrigin != null ? trackingOrigin.TransformPoint(pose.position) : pose.position;
            return true;
        }

        // ----------------------------------------------------------------- ray

        private void UpdateRay(int side, InputDeviceCharacteristics hand, RectTransform plane,
                               IReadOnlyList<PanelButton> buttons)
        {
            LineRenderer line = rays[side];
            if (!TryGetController(hand, out InputDevice device, out Vector3 origin, out Vector3 direction))
            {
                HideRay(side);
                triggerHeld[side] = false;
                return;
            }

            float trigger = device.TryGetFeatureValue(CommonUsages.trigger, out float t) ? t : 0f;
            bool pressedNow = false;
            if (!triggerHeld[side] && trigger > TriggerPress) { triggerHeld[side] = true; pressedNow = true; }
            else if (triggerHeld[side] && trigger < TriggerRelease) { triggerHeld[side] = false; }

            float denom = Vector3.Dot(direction, plane.forward);
            float dist = denom > 1e-4f ? Vector3.Dot(plane.position - origin, plane.forward) / denom : -1f;
            if (dist <= 0f || dist > RayMaxDistance)
            {
                HideRay(side);
                return;
            }

            Vector3 point = origin + direction * dist;
            if (!NearCanvas(plane, point))
            {
                HideRay(side);
                return;
            }

            line.enabled = true;
            line.SetPosition(0, origin);
            line.SetPosition(1, point);
            cursors[side].gameObject.SetActive(true);
            cursors[side].position = point;

            PanelButton hit = Nearest(buttons, point, RayMarginUnits);
            if (hit == null) return;
            hit.SetHovered(true);
            if (pressedNow) hit.Click();
        }

        private static bool NearCanvas(RectTransform canvas, Vector3 world)
        {
            Vector3 local = canvas.InverseTransformPoint(world);
            Rect r = canvas.rect;
            return local.x >= r.xMin - NearMarginUnits && local.x <= r.xMax + NearMarginUnits
                && local.y >= r.yMin - NearMarginUnits && local.y <= r.yMax + NearMarginUnits;
        }

        private bool TryGetController(InputDeviceCharacteristics hand, out InputDevice device,
                                      out Vector3 origin, out Vector3 direction)
        {
            origin = default;
            direction = default;
            device = default;

            InputDevices.GetDevicesWithCharacteristics(HeldController | hand, devices);
            bool found = false;
            foreach (var candidate in devices)
            {
                if (!candidate.isValid) continue;
                if ((candidate.characteristics & InputDeviceCharacteristics.HandTracking) != 0) continue;
                device = candidate;
                found = true;
                break;
            }
            if (!found) return false;
            if (!device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) || !tracked) return false;

            AimUsages aim = ResolveAim(device);
            Vector3 pos = default;
            Quaternion rot = default;
            bool gotAim = aim.hasAim
                && device.TryGetFeatureValue(aim.position, out pos)
                && device.TryGetFeatureValue(aim.rotation, out rot);
            if (!gotAim)
            {
                if (!(device.TryGetFeatureValue(CommonUsages.devicePosition, out pos) &&
                      device.TryGetFeatureValue(CommonUsages.deviceRotation, out rot)))
                    return false;
            }

            if (trackingOrigin != null)
            {
                pos = trackingOrigin.TransformPoint(pos);
                rot = trackingOrigin.rotation * rot;
            }
            origin = pos;
            direction = rot * Vector3.forward;
            return true;
        }

        // Finds the device's aim-pose features by name (any Vector3 / Quaternion
        // usage whose name contains "pointer", e.g. PointerPosition). Done once
        // per device and logged, so a headset log shows whether the ray uses
        // the aim pose or falls back to the grip pose.
        private AimUsages ResolveAim(InputDevice device)
        {
            string key = device.name ?? "";
            if (aimByDevice.TryGetValue(key, out AimUsages cached)) return cached;

            var aim = new AimUsages();
            bool hasPos = false, hasRot = false;
            usageScratch.Clear();
            if (device.TryGetFeatureUsages(usageScratch))
            {
                foreach (InputFeatureUsage u in usageScratch)
                {
                    if (u.name.IndexOf("pointer", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!hasPos && u.type == typeof(Vector3)) { aim.position = u.As<Vector3>(); hasPos = true; }
                    else if (!hasRot && u.type == typeof(Quaternion)) { aim.rotation = u.As<Quaternion>(); hasRot = true; }
                }
            }
            aim.hasAim = hasPos && hasRot;
            aimByDevice[key] = aim;

            if (aim.hasAim)
                Debug.Log($"[PanelPointer] '{key}': ray uses aim pose ({aim.position.name}, {aim.rotation.name}).");
            else
            {
                var names = new System.Text.StringBuilder();
                foreach (InputFeatureUsage u in usageScratch) names.Append(u.name).Append(' ');
                Debug.LogWarning($"[PanelPointer] '{key}': no aim pose found, ray falls back to the grip pose. " +
                                 $"Features: {names}");
            }
            return aim;
        }

        // ------------------------------------------------------------- helpers

        /// <summary>The visible button closest to a point, within marginUnits of its edge.</summary>
        private static PanelButton Nearest(IReadOnlyList<PanelButton> buttons, Vector3 world, float marginUnits)
        {
            PanelButton best = null;
            float bestDistance = marginUnits;
            for (int i = 0; i < buttons.Count; i++)
            {
                PanelButton b = buttons[i];
                if (!b.Visible) continue;
                float d = b.DistanceUnits(world);
                if (d <= bestDistance)
                {
                    best = b;
                    bestDistance = d;
                    if (d == 0f) break;
                }
            }
            return best;
        }

        private static PanelButton Hit(IReadOnlyList<PanelButton> buttons, Vector3 world, float margin)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                PanelButton b = buttons[i];
                if (b.Visible && b.Contains(world, margin)) return b;
            }
            return null;
        }
    }
}
