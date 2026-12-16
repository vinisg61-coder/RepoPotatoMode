using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace RepoPotatoMode
{
    internal sealed partial class PotatoController
    {
        private sealed class BehaviourSnapshot
        {
            public Behaviour Behaviour;
            public bool OriginalEnabled;
        }

        private sealed class UrpCameraSnapshot
        {
            public Component Component;
            public PropertyInfo PostProp;
            public bool OriginalPost;
            public PropertyInfo ShadowsProp;
            public bool OriginalShadows;
            public PropertyInfo AntiAliasingProp;
            public object OriginalAntiAliasing;
            public object AntiAliasingOffValue;
        }

        private readonly Dictionary<int, BehaviourSnapshot> _ppBehaviours = new Dictionary<int, BehaviourSnapshot>();
        private readonly Dictionary<int, UrpCameraSnapshot> _urpCameras = new Dictionary<int, UrpCameraSnapshot>();

        private bool _postProcessTypesResolved;
        private Type _postProcessLayerType;
        private Type _postProcessVolumeType;
        private Type _urpVolumeType;
        private Type _urpCameraDataType;
        private PropertyInfo _urpPostProp;
        private PropertyInfo _urpShadowsProp;
        private PropertyInfo _urpAntiAliasingProp;

        private void ResolvePostProcessingApi()
        {
            if (_postProcessTypesResolved)
            {
                return;
            }

            _postProcessTypesResolved = true;

            // Built-in + Post Processing Stack v2 (R.E.P.O. usa este caminho).
            _postProcessLayerType = ReflectionHelper.FindType(
                "UnityEngine.Rendering.PostProcessing.PostProcessLayer",
                "Unity.Postprocessing.Runtime");
            _postProcessVolumeType = ReflectionHelper.FindType(
                "UnityEngine.Rendering.PostProcessing.PostProcessVolume",
                "Unity.Postprocessing.Runtime");

            // URP (Volume e UniversalAdditionalCameraData), caso existam na instalacao.
            _urpVolumeType = ReflectionHelper.FindType(
                "UnityEngine.Rendering.Volume",
                "Unity.RenderPipelines.Core.Runtime");
            _urpCameraDataType = ReflectionHelper.FindType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData",
                "Unity.RenderPipelines.Universal.Runtime");

            if (_urpCameraDataType != null)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
                _urpPostProp = _urpCameraDataType.GetProperty("renderPostProcessing", flags);
                _urpShadowsProp = _urpCameraDataType.GetProperty("renderShadows", flags);
                _urpAntiAliasingProp = _urpCameraDataType.GetProperty("antialiasing", flags);
            }
        }

        private void ApplyPostProcessing(bool disable)
        {
            ResolvePostProcessingApi();

            if (!disable)
            {
                RestorePostProcessBehaviours();
                return;
            }

            CollectAndDisableBehaviours(_postProcessLayerType);
            CollectAndDisableBehaviours(_postProcessVolumeType);
            CollectAndDisableBehaviours(_urpVolumeType);
            CleanupBehaviourSnapshots();
        }

        private void RestorePostProcessing()
        {
            RestorePostProcessBehaviours();
            RestoreUrpCameraData();
        }

        private void CollectAndDisableBehaviours(Type type)
        {
            if (type == null)
            {
                return;
            }

            UnityEngine.Object[] objects;
            try
            {
                objects = Resources.FindObjectsOfTypeAll(type);
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[Pos-processamento] FindObjectsOfTypeAll({type.Name}): {e}");
                return;
            }

            for (int i = 0; i < objects.Length; i++)
            {
                Behaviour behaviour = objects[i] as Behaviour;
                if (behaviour == null)
                {
                    continue;
                }

                try
                {
                    GameObject go = behaviour.gameObject;
                    if (go == null || !go.scene.IsValid())
                    {
                        // Ignora assets/prefabs fora de uma cena carregada.
                        continue;
                    }

                    int id = behaviour.GetInstanceID();
                    if (!_ppBehaviours.TryGetValue(id, out BehaviourSnapshot snapshot) ||
                        !ReferenceEquals(snapshot.Behaviour, behaviour))
                    {
                        snapshot = new BehaviourSnapshot
                        {
                            Behaviour = behaviour,
                            OriginalEnabled = behaviour.enabled
                        };
                        _ppBehaviours[id] = snapshot;
                    }

                    if (behaviour.enabled)
                    {
                        behaviour.enabled = false;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Pos-processamento] {type.Name}: {e}");
                }
            }
        }

        private void CleanupBehaviourSnapshots()
        {
            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, BehaviourSnapshot> pair in _ppBehaviours)
            {
                if (pair.Value.Behaviour == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _ppBehaviours.Remove(_cleanupKeys[i]);
            }
        }

        private void RestorePostProcessBehaviours()
        {
            foreach (BehaviourSnapshot snapshot in _ppBehaviours.Values)
            {
                try
                {
                    if (snapshot.Behaviour != null && snapshot.Behaviour.enabled != snapshot.OriginalEnabled)
                    {
                        snapshot.Behaviour.enabled = snapshot.OriginalEnabled;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Pos-processamento/restore] {e}");
                }
            }

            _ppBehaviours.Clear();
        }

        // ------------------------------------------------------------------
        // URP (Volume ja e tratado acima; aqui ficam camera data e asset)
        // ------------------------------------------------------------------

        private void ApplyUrp(PotatoSettings settings)
        {
            ApplyUrpCameraData(settings.DisableShadows, settings.DisablePostProcessing);
            ApplyUrpAssetRenderScale(settings.RenderScale);
        }

        private void RestoreUrp()
        {
            RestoreUrpCameraData();
            RestoreUrpAssetRenderScale();
        }

        private void ApplyUrpCameraData(bool disableShadows, bool disablePostProcessing)
        {
            if (_urpCameraDataType == null)
            {
                return;
            }

            Camera[] cameras = Camera.allCameras;
            foreach (Camera camera in cameras)
            {
                if (camera == null)
                {
                    continue;
                }

                try
                {
                    Component component = camera.gameObject.GetComponent(_urpCameraDataType);
                    if (component == null)
                    {
                        continue;
                    }

                    int id = component.GetInstanceID();
                    if (!_urpCameras.TryGetValue(id, out UrpCameraSnapshot snapshot) ||
                        !ReferenceEquals(snapshot.Component, component))
                    {
                        snapshot = CaptureUrpCamera(component);
                        if (snapshot == null)
                        {
                            continue;
                        }

                        _urpCameras[id] = snapshot;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[URP/camera] {e}");
                }
            }

            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, UrpCameraSnapshot> pair in _urpCameras)
            {
                UrpCameraSnapshot snapshot = pair.Value;
                if (snapshot.Component == null)
                {
                    _cleanupKeys.Add(pair.Key);
                    continue;
                }

                try
                {
                    if (snapshot.PostProp != null)
                    {
                        SetPropertyIfDifferent(
                            snapshot.Component,
                            snapshot.PostProp,
                            disablePostProcessing ? (object)false : snapshot.OriginalPost);
                    }

                    if (snapshot.AntiAliasingProp != null && snapshot.AntiAliasingOffValue != null)
                    {
                        SetPropertyIfDifferent(
                            snapshot.Component,
                            snapshot.AntiAliasingProp,
                            disablePostProcessing ? snapshot.AntiAliasingOffValue : snapshot.OriginalAntiAliasing);
                    }

                    if (snapshot.ShadowsProp != null)
                    {
                        SetPropertyIfDifferent(
                            snapshot.Component,
                            snapshot.ShadowsProp,
                            disableShadows ? (object)false : snapshot.OriginalShadows);
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[URP/camera/downgrade] {e}");
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _urpCameras.Remove(_cleanupKeys[i]);
            }
        }

        private UrpCameraSnapshot CaptureUrpCamera(Component component)
        {
            UrpCameraSnapshot snapshot = new UrpCameraSnapshot
            {
                Component = component
            };

            try
            {
                if (_urpPostProp != null && _urpPostProp.CanRead && _urpPostProp.PropertyType == typeof(bool))
                {
                    snapshot.PostProp = _urpPostProp;
                    snapshot.OriginalPost = (bool)_urpPostProp.GetValue(component, null);
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[URP/camera/post] {e}");
            }

            try
            {
                if (_urpShadowsProp != null && _urpShadowsProp.CanRead && _urpShadowsProp.PropertyType == typeof(bool))
                {
                    snapshot.ShadowsProp = _urpShadowsProp;
                    snapshot.OriginalShadows = (bool)_urpShadowsProp.GetValue(component, null);
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[URP/camera/shadows] {e}");
            }

            try
            {
                if (_urpAntiAliasingProp != null && _urpAntiAliasingProp.CanRead && _urpAntiAliasingProp.CanWrite)
                {
                    Type propertyType = _urpAntiAliasingProp.PropertyType;
                    if (propertyType.IsEnum)
                    {
                        snapshot.AntiAliasingProp = _urpAntiAliasingProp;
                        snapshot.AntiAliasingOffValue = Enum.ToObject(propertyType, 0);
                        snapshot.OriginalAntiAliasing = _urpAntiAliasingProp.GetValue(component, null);
                    }
                    else if (propertyType == typeof(int))
                    {
                        snapshot.AntiAliasingProp = _urpAntiAliasingProp;
                        snapshot.AntiAliasingOffValue = 0;
                        snapshot.OriginalAntiAliasing = _urpAntiAliasingProp.GetValue(component, null);
                    }
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[URP/camera/aa] {e}");
            }

            return snapshot;
        }

        private void RestoreUrpCameraData()
        {
            foreach (UrpCameraSnapshot snapshot in _urpCameras.Values)
            {
                try
                {
                    if (snapshot.Component == null)
                    {
                        continue;
                    }

                    if (snapshot.PostProp != null)
                    {
                        SetPropertyIfDifferent(snapshot.Component, snapshot.PostProp, snapshot.OriginalPost);
                    }

                    if (snapshot.AntiAliasingProp != null && snapshot.OriginalAntiAliasing != null)
                    {
                        SetPropertyIfDifferent(snapshot.Component, snapshot.AntiAliasingProp, snapshot.OriginalAntiAliasing);
                    }

                    if (snapshot.ShadowsProp != null)
                    {
                        SetPropertyIfDifferent(snapshot.Component, snapshot.ShadowsProp, snapshot.OriginalShadows);
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[URP/camera/restore] {e}");
                }
            }

            _urpCameras.Clear();
        }

        private static void SetPropertyIfDifferent(Component target, PropertyInfo property, object desired)
        {
            if (target == null || property == null || !property.CanRead || !property.CanWrite)
            {
                return;
            }

            object current = property.GetValue(target, null);
            if (Equals(current, desired))
            {
                return;
            }

            property.SetValue(target, desired, null);
        }
    }
}
