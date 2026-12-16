using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoPotatoMode
{
    internal sealed partial class PotatoController
    {
        private sealed class LightSnapshot
        {
            public Light Target;
            public LightShadows OriginalShadows;
        }

        private sealed class ParticleSnapshot
        {
            public ParticleSystem System;
            public ParticleSystemRenderer Renderer;
            public bool OriginalEmission;
            public bool OriginalRendererEnabled;
            public bool HasRenderer;
        }

        private sealed class CameraSnapshot
        {
            public Camera Target;
            public bool OriginalAllowHdr;
            public bool OriginalAllowMsaa;
            public bool OriginalUseOcclusionCulling;
            public float OriginalFarClipPlane;
            public bool FarClipOverridden;
            public Rect OriginalRect;
            public bool RectOverridden;
        }

        private sealed class AspectComponentSnapshot
        {
            public Behaviour Component;
            public bool OriginalEnabled;
        }

        private readonly Dictionary<int, LightSnapshot> _lights = new Dictionary<int, LightSnapshot>();
        private readonly Dictionary<int, ParticleSnapshot> _particles = new Dictionary<int, ParticleSnapshot>();
        private readonly Dictionary<int, CameraSnapshot> _cameras = new Dictionary<int, CameraSnapshot>();
        private readonly Dictionary<int, AspectComponentSnapshot> _aspectComponents =
            new Dictionary<int, AspectComponentSnapshot>();
        private Camera _aspectScannedCamera;

        private bool _fogTracked;
        private bool _fogOriginal;
        private bool _fogApplied;

        // ------------------------------------------------------------------
        // Luzes (sombras por luz)
        // ------------------------------------------------------------------

        private void ApplyLights(bool disableShadows)
        {
            if (!disableShadows)
            {
                RestoreLights();
                return;
            }

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            foreach (Light light in lights)
            {
                if (light == null)
                {
                    continue;
                }

                try
                {
                    int id = light.GetInstanceID();
                    if (!_lights.TryGetValue(id, out LightSnapshot snapshot) || !ReferenceEquals(snapshot.Target, light))
                    {
                        snapshot = new LightSnapshot
                        {
                            Target = light,
                            OriginalShadows = light.shadows
                        };
                        _lights[id] = snapshot;
                    }

                    if (light.shadows != LightShadows.None)
                    {
                        light.shadows = LightShadows.None;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Luzes] {e}");
                }
            }

            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, LightSnapshot> pair in _lights)
            {
                if (pair.Value.Target == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _lights.Remove(_cleanupKeys[i]);
            }
        }

        private void RestoreLights()
        {
            foreach (LightSnapshot snapshot in _lights.Values)
            {
                try
                {
                    if (snapshot.Target != null && snapshot.Target.shadows != snapshot.OriginalShadows)
                    {
                        snapshot.Target.shadows = snapshot.OriginalShadows;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Luzes/restore] {e}");
                }
            }

            _lights.Clear();
        }

        // ------------------------------------------------------------------
        // Particulas e neblina
        // ------------------------------------------------------------------

        private void ApplyParticlesAndFog(bool disable)
        {
            if (!disable)
            {
                RestoreParticles();
                RestoreFog();
                return;
            }

            ApplyFog();
            ApplyParticles();
        }

        private void RestoreParticlesAndFog()
        {
            RestoreParticles();
            RestoreFog();
        }

        private void ApplyFog()
        {
            bool current = RenderSettings.fog;

            if (!_fogTracked)
            {
                _fogTracked = true;
                _fogOriginal = current;
            }
            else if (current != _fogApplied)
            {
                // A cena ou o EnvironmentDirector mudou o valor: guarda o novo valor original.
                _fogOriginal = current;
            }

            _fogApplied = false;
            if (current)
            {
                RenderSettings.fog = false;
            }
        }

        private void RestoreFog()
        {
            if (!_fogTracked)
            {
                return;
            }

            bool original = _fogOriginal;
            _fogTracked = false;
            if (RenderSettings.fog != original)
            {
                RenderSettings.fog = original;
            }
        }

        private void ApplyParticles()
        {
            ParticleSystem[] systems = UnityEngine.Object.FindObjectsByType<ParticleSystem>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            foreach (ParticleSystem system in systems)
            {
                if (system == null)
                {
                    continue;
                }

                try
                {
                    int id = system.GetInstanceID();
                    if (!_particles.TryGetValue(id, out ParticleSnapshot snapshot) || !ReferenceEquals(snapshot.System, system))
                    {
                        snapshot = CreateParticleSnapshot(system);
                        if (snapshot == null)
                        {
                            continue;
                        }

                        _particles[id] = snapshot;
                    }

                    ParticleSystem.EmissionModule emission = system.emission;
                    if (emission.enabled)
                    {
                        emission.enabled = false;
                    }

                    if (snapshot.Renderer != null && snapshot.Renderer.enabled)
                    {
                        snapshot.Renderer.enabled = false;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Particulas] {e}");
                }
            }

            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, ParticleSnapshot> pair in _particles)
            {
                if (pair.Value.System == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _particles.Remove(_cleanupKeys[i]);
            }
        }

        private static ParticleSnapshot CreateParticleSnapshot(ParticleSystem system)
        {
            ParticleSnapshot snapshot = new ParticleSnapshot
            {
                System = system
            };

            ParticleSystem.EmissionModule emission = system.emission;
            snapshot.OriginalEmission = emission.enabled;

            ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                snapshot.Renderer = renderer;
                snapshot.HasRenderer = true;
                snapshot.OriginalRendererEnabled = renderer.enabled;
            }

            return snapshot;
        }

        private void RestoreParticles()
        {
            foreach (ParticleSnapshot snapshot in _particles.Values)
            {
                try
                {
                    if (snapshot.System != null)
                    {
                        ParticleSystem.EmissionModule emission = snapshot.System.emission;
                        if (emission.enabled != snapshot.OriginalEmission)
                        {
                            emission.enabled = snapshot.OriginalEmission;
                        }
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Particulas/restore emission] {e}");
                }

                try
                {
                    if (snapshot.HasRenderer && snapshot.Renderer != null &&
                        snapshot.Renderer.enabled != snapshot.OriginalRendererEnabled)
                    {
                        snapshot.Renderer.enabled = snapshot.OriginalRendererEnabled;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Particulas/restore renderer] {e}");
                }
            }

            _particles.Clear();
        }

        // ------------------------------------------------------------------
        // Cameras (HDR/MSAA/oclusao, far clip curto da Camera.main)
        // ------------------------------------------------------------------

        private void ApplyCameras()
        {
            Camera mainCamera = Camera.main;
            Camera[] cameras = Camera.allCameras;
            bool mainProcessed = false;

            foreach (Camera camera in cameras)
            {
                if (camera == null)
                {
                    continue;
                }

                try
                {
                    CameraSnapshot snapshot = GetOrCreateCameraSnapshot(camera);
                    bool isMain = mainCamera != null && camera == mainCamera;
                    ApplyCameraDowngrade(camera, snapshot, isMain);
                    if (isMain)
                    {
                        mainProcessed = true;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Cameras] {e}");
                }
            }

            // Camera.main pode existir fora de Camera.allCameras (ex.: camera desabilitada no frame).
            if (mainCamera != null && !mainProcessed)
            {
                try
                {
                    CameraSnapshot snapshot = GetOrCreateCameraSnapshot(mainCamera);
                    ApplyCameraDowngrade(mainCamera, snapshot, true);
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Cameras/main] {e}");
                }
            }

            // Tela cheia esticada: Camera.main sempre com viewport cheio (sem letterbox/pillarbox)
            // e qualquer componente de controle de aspect ratio desligado.
            if (mainCamera != null && _resolutionForceRequested)
            {
                try
                {
                    ApplyMainCameraConstraints(mainCamera, true);
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Cameras/aspect] {e}");
                }
            }

            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, CameraSnapshot> pair in _cameras)
            {
                if (pair.Value.Target == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _cameras.Remove(_cleanupKeys[i]);
            }
        }

        private CameraSnapshot GetOrCreateCameraSnapshot(Camera camera)
        {
            int id = camera.GetInstanceID();
            if (!_cameras.TryGetValue(id, out CameraSnapshot snapshot) || snapshot.Target == null || snapshot.Target != camera)
            {
                snapshot = new CameraSnapshot
                {
                    Target = camera,
                    OriginalAllowHdr = camera.allowHDR,
                    OriginalAllowMsaa = camera.allowMSAA,
                    OriginalUseOcclusionCulling = camera.useOcclusionCulling,
                    OriginalFarClipPlane = camera.farClipPlane,
                    OriginalRect = camera.rect
                };
                _cameras[id] = snapshot;
            }

            return snapshot;
        }

        private static void ApplyCameraDowngrade(Camera camera, CameraSnapshot snapshot, bool isMain)
        {
            if (camera.allowHDR)
            {
                camera.allowHDR = false;
            }

            if (camera.allowMSAA)
            {
                camera.allowMSAA = false;
            }

            if (camera.useOcclusionCulling)
            {
                camera.useOcclusionCulling = false;
            }

            if (isMain)
            {
                if (!NearlyEqual(camera.farClipPlane, SurvivalFarClipPlane))
                {
                    camera.farClipPlane = SurvivalFarClipPlane;
                }

                snapshot.FarClipOverridden = true;
            }
            else if (snapshot.FarClipOverridden)
            {
                if (!NearlyEqual(camera.farClipPlane, snapshot.OriginalFarClipPlane))
                {
                    camera.farClipPlane = snapshot.OriginalFarClipPlane;
                }

                snapshot.FarClipOverridden = false;
            }

            if (!isMain && snapshot.RectOverridden)
            {
                if (camera.rect != snapshot.OriginalRect)
                {
                    camera.rect = snapshot.OriginalRect;
                }

                snapshot.RectOverridden = false;
            }
        }

        private void ApplyMainCameraConstraints(Camera mainCamera, bool rescanAspect)
        {
            if (mainCamera == null || !_resolutionForceRequested)
            {
                return;
            }

            CameraSnapshot snapshot = GetOrCreateCameraSnapshot(mainCamera);
            snapshot.RectOverridden = true;

            Rect fullRect = new Rect(0f, 0f, 1f, 1f);
            if (mainCamera.rect != fullRect)
            {
                mainCamera.rect = fullRect;
            }

            ApplyAspectControlDisable(mainCamera, rescanAspect);
        }

        private void ApplyAspectControlDisable(Camera camera, bool rescan)
        {
            if (!ReferenceEquals(_aspectScannedCamera, camera))
            {
                RestoreAspectControlComponents();
                _aspectScannedCamera = camera;
                rescan = true;
            }

            if (rescan)
            {
                ScanAspectControlComponents(camera);
            }

            foreach (AspectComponentSnapshot snapshot in _aspectComponents.Values)
            {
                try
                {
                    if (snapshot.Component != null && snapshot.OriginalEnabled && snapshot.Component.enabled)
                    {
                        snapshot.Component.enabled = false;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Cameras/aspect disable] {e}");
                }
            }
        }

        private void ScanAspectControlComponents(Camera camera)
        {
            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, AspectComponentSnapshot> pair in _aspectComponents)
            {
                if (pair.Value.Component == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _aspectComponents.Remove(_cleanupKeys[i]);
            }

            Component[] components = camera.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (!(component is Behaviour behaviour) || !IsAspectControlType(component.GetType().Name))
                {
                    continue;
                }

                int id = behaviour.GetInstanceID();
                if (_aspectComponents.ContainsKey(id))
                {
                    continue;
                }

                _aspectComponents[id] = new AspectComponentSnapshot
                {
                    Component = behaviour,
                    OriginalEnabled = behaviour.enabled
                };
            }
        }

        private static bool IsAspectControlType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return false;
            }

            return typeName.IndexOf("Aspect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   typeName.IndexOf("Letterbox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   typeName.IndexOf("Pillarbox", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void RestoreAspectControlComponents()
        {
            foreach (AspectComponentSnapshot snapshot in _aspectComponents.Values)
            {
                try
                {
                    if (snapshot.Component != null && snapshot.Component.enabled != snapshot.OriginalEnabled)
                    {
                        snapshot.Component.enabled = snapshot.OriginalEnabled;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Cameras/aspect restore] {e}");
                }
            }

            _aspectComponents.Clear();
            _aspectScannedCamera = null;
        }

        private void RestoreCameraAspectOverrides()
        {
            foreach (CameraSnapshot snapshot in _cameras.Values)
            {
                try
                {
                    if (snapshot.Target != null && snapshot.RectOverridden &&
                        snapshot.Target.rect != snapshot.OriginalRect)
                    {
                        snapshot.Target.rect = snapshot.OriginalRect;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Cameras/aspect restore rect] {e}");
                }

                snapshot.RectOverridden = false;
            }

            RestoreAspectControlComponents();
        }

        private void RestoreCameras()
        {
            foreach (CameraSnapshot snapshot in _cameras.Values)
            {
                try
                {
                    if (snapshot.Target == null)
                    {
                        continue;
                    }

                    if (snapshot.Target.allowHDR != snapshot.OriginalAllowHdr)
                    {
                        snapshot.Target.allowHDR = snapshot.OriginalAllowHdr;
                    }

                    if (snapshot.Target.allowMSAA != snapshot.OriginalAllowMsaa)
                    {
                        snapshot.Target.allowMSAA = snapshot.OriginalAllowMsaa;
                    }

                    if (snapshot.Target.useOcclusionCulling != snapshot.OriginalUseOcclusionCulling)
                    {
                        snapshot.Target.useOcclusionCulling = snapshot.OriginalUseOcclusionCulling;
                    }

                    if (snapshot.FarClipOverridden &&
                        !NearlyEqual(snapshot.Target.farClipPlane, snapshot.OriginalFarClipPlane))
                    {
                        snapshot.Target.farClipPlane = snapshot.OriginalFarClipPlane;
                    }

                    if (snapshot.RectOverridden && snapshot.Target.rect != snapshot.OriginalRect)
                    {
                        snapshot.Target.rect = snapshot.OriginalRect;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Cameras/restore] {e}");
                }
            }

            RestoreAspectControlComponents();
            _cameras.Clear();
        }
    }
}
