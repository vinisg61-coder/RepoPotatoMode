using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace RepoPotatoMode
{
    internal sealed partial class PotatoController
    {
        // ==================================================================
        // Modo Sobrevivencia / HD 2000
        // ==================================================================

        private static readonly Color SurvivalAmbientLight = new Color(0.55f, 0.55f, 0.55f, 1f);
        private static readonly int[] SurvivalPresetWidths = { 320, 426, 640, 854 };
        private static readonly int[] SurvivalPresetHeights = { 180, 240, 360, 480 };
        private const float SurvivalFarClipPlane = 35f;
        private const float SurvivalResolutionSettleSeconds = 0.6f;
        private const float SurvivalExclusiveCheckSeconds = 0.5f;

        // ------------------------------------------------------------------
        // Shaders, materiais e sombras por renderer
        // ------------------------------------------------------------------

        private sealed class RendererSnapshot
        {
            public Renderer Renderer;
            public Material[] OriginalMaterials;
            public Material[] AppliedMaterials;
            public bool OriginalReceiveShadows;
            public ShadowCastingMode OriginalShadowCastingMode;
        }

        private sealed class ReplacementMaterialEntry
        {
            public Material Source;
            public Material Replacement;
        }

        private readonly Dictionary<int, RendererSnapshot> _rendererSnapshots =
            new Dictionary<int, RendererSnapshot>();
        private readonly Dictionary<int, ReplacementMaterialEntry> _replacementMaterials =
            new Dictionary<int, ReplacementMaterialEntry>();
        private readonly HashSet<Material> _usedReplacementMaterials = new HashSet<Material>();

        private bool _simpleShaderResolved;
        private Shader _simpleShader;
        private int _playerVisualsLocalLayer = -2;

        /// <summary>
        /// Renderers do proprio jogador (olhos, cabeca, corpo, luvas) ficam na layer
        /// "PlayerVisualsLocal" e sao escondidos pelo jogo com ShadowCastingMode.ShadowsOnly.
        /// Trocar ShadowsOnly por Off (ou o material) os faria aparecer na frente da camera.
        /// </summary>
        private bool IsLocalPlayerVisual(Renderer renderer)
        {
            if (renderer == null)
            {
                return false;
            }

            if (_playerVisualsLocalLayer == -2)
            {
                _playerVisualsLocalLayer = LayerMask.NameToLayer("PlayerVisualsLocal");
            }

            return _playerVisualsLocalLayer >= 0 && renderer.gameObject.layer == _playerVisualsLocalLayer;
        }

        /// <summary>
        /// On/TwoSided aparecem na camera e projetam sombra; Off continua sendo desenhado
        /// pela camera (apenas sem projetar sombra). ShadowsOnly e o modo usado pelo jogo
        /// para esconder um objeto mantendo apenas a sombra, entao nunca deve virar Off.
        /// </summary>
        private static bool ShouldDowngradeShadowCasting(ShadowCastingMode mode)
        {
            return mode == ShadowCastingMode.On || mode == ShadowCastingMode.TwoSided;
        }

        private void ApplyRendererOptimizations(bool replaceHeavyShaders)
        {
            if (!replaceHeavyShaders)
            {
                RestoreRendererOptimizations();
                return;
            }

            MeshRenderer[] meshRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            SkinnedMeshRenderer[] skinnedRenderers = UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            ProcessRenderers(meshRenderers);
            ProcessRenderers(skinnedRenderers);

            // Todos os demais Renderer (particulas, sprites, linhas, trilhas) tambem
            // tem sombras desligadas e snapshotadas para restauracao.
            Renderer[] allRenderers = UnityEngine.Object.FindObjectsByType<Renderer>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            ProcessRendererShadows(allRenderers);

            CleanupRendererSnapshots();
            CleanupReplacementMaterialCache();
        }

        private void ProcessRendererShadows(Renderer[] renderers)
        {
            if (renderers == null)
            {
                return;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (IsLocalPlayerVisual(renderer))
                {
                    ReleaseLocalVisualSnapshot(renderer);
                    continue;
                }

                try
                {
                    int id = renderer.GetInstanceID();
                    if (!_rendererSnapshots.TryGetValue(id, out RendererSnapshot snapshot) ||
                        snapshot.Renderer == null || snapshot.Renderer != renderer)
                    {
                        snapshot = new RendererSnapshot
                        {
                            Renderer = renderer,
                            OriginalMaterials = null,
                            OriginalReceiveShadows = renderer.receiveShadows,
                            OriginalShadowCastingMode = renderer.shadowCastingMode
                        };
                        _rendererSnapshots[id] = snapshot;
                    }

                    if (renderer.receiveShadows)
                    {
                        renderer.receiveShadows = false;
                    }

                    if (ShouldDowngradeShadowCasting(renderer.shadowCastingMode))
                    {
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Shaders/sombras renderer] {e}");
                }
            }
        }

        private void ProcessRenderers(Renderer[] renderers)
        {
            if (renderers == null)
            {
                return;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (IsLocalPlayerVisual(renderer))
                {
                    ReleaseLocalVisualSnapshot(renderer);
                    continue;
                }

                try
                {
                    int id = renderer.GetInstanceID();
                    if (!_rendererSnapshots.TryGetValue(id, out RendererSnapshot snapshot) ||
                        snapshot.Renderer == null || snapshot.Renderer != renderer)
                    {
                        snapshot = new RendererSnapshot
                        {
                            Renderer = renderer,
                            OriginalMaterials = CloneMaterialArray(renderer.sharedMaterials),
                            OriginalReceiveShadows = renderer.receiveShadows,
                            OriginalShadowCastingMode = renderer.shadowCastingMode
                        };
                        _rendererSnapshots[id] = snapshot;
                    }

                    if (renderer.receiveShadows)
                    {
                        renderer.receiveShadows = false;
                    }

                    if (ShouldDowngradeShadowCasting(renderer.shadowCastingMode))
                    {
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }

                    Material[] current = renderer.sharedMaterials;

                    if (snapshot.AppliedMaterials != null &&
                        !MaterialArraysEqual(current, snapshot.AppliedMaterials))
                    {
                        // O jogo trocou/instanciou materiais por fora enquanto o override estava ativo.
                        // Slots que ainda sao nossos (inclusive clones criados pelo jogo a partir do
                        // nosso material) mantem o material original salvo; slots externos viram a nova baseline.
                        snapshot.OriginalMaterials = MergeExternalMaterialChanges(current, snapshot);
                        snapshot.AppliedMaterials = null;
                    }
                    else if (snapshot.AppliedMaterials == null &&
                             !MaterialArraysEqual(current, snapshot.OriginalMaterials))
                    {
                        snapshot.OriginalMaterials = CloneMaterialArray(current);
                    }

                    Material[] sources = snapshot.OriginalMaterials;
                    Material[] desired = BuildReplacementArray(sources, current, out bool anyReplaced);

                    if (anyReplaced)
                    {
                        if (!MaterialArraysEqual(current, desired))
                        {
                            renderer.sharedMaterials = desired;
                        }

                        if (snapshot.AppliedMaterials == null ||
                            !MaterialArraysEqual(desired, snapshot.AppliedMaterials))
                        {
                            snapshot.AppliedMaterials = desired;
                        }
                    }
                    else
                    {
                        if (!MaterialArraysEqual(current, sources))
                        {
                            renderer.sharedMaterials = sources;
                        }

                        snapshot.AppliedMaterials = null;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Shaders/renderer] {e}");
                }
            }
        }

        private Material[] MergeExternalMaterialChanges(Material[] current, RendererSnapshot snapshot)
        {
            Material[] original = snapshot.OriginalMaterials;
            Material[] merged = new Material[current.Length];

            for (int i = 0; i < current.Length; i++)
            {
                if (IsOurMaterial(current[i]))
                {
                    merged[i] = (original != null && i < original.Length) ? original[i] : null;
                }
                else
                {
                    merged[i] = current[i];
                }
            }

            return merged;
        }

        /// <summary>
        /// Verdadeiro para materiais criados pelo mod (ou clones/instancias feitos pelo jogo
        /// a partir deles), que usam o shader simples e carregam o sufixo " [Potato]".
        /// </summary>
        private bool IsOurMaterial(Material material)
        {
            if (material == null)
            {
                return false;
            }

            Shader simple = _simpleShader;
            if (simple == null || material.shader != simple)
            {
                return false;
            }

            string name = material.name;
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return name.EndsWith(" [Potato]", StringComparison.Ordinal) ||
                   name.IndexOf(" [Potato] (", StringComparison.Ordinal) >= 0;
        }

        private Material[] BuildReplacementArray(Material[] sources, Material[] fallback, out bool anyReplaced)
        {
            anyReplaced = false;
            int length = sources.Length;
            Material[] result = new Material[length];
            Shader simple = ResolveSimpleShader();

            for (int i = 0; i < length; i++)
            {
                Material source = sources[i];
                Material fallbackMaterial = (fallback != null && i < fallback.Length) ? fallback[i] : null;

                if (source == null)
                {
                    result[i] = fallbackMaterial;
                    if (!ReferenceEquals(result[i], source))
                    {
                        anyReplaced = true;
                    }

                    continue;
                }

                if (simple == null || !ShouldReplaceShader(source.shader, simple))
                {
                    result[i] = source;
                    continue;
                }

                Material replacement = GetOrCreateReplacement(source, simple);
                if (replacement == null)
                {
                    result[i] = source;
                    continue;
                }

                result[i] = replacement;
                anyReplaced = true;
            }

            return result;
        }

        private Shader ResolveSimpleShader()
        {
            if (_simpleShaderResolved)
            {
                return _simpleShader;
            }

            _simpleShaderResolved = true;

            string[] candidates =
            {
                "Universal Render Pipeline/Unlit",
                "Universal Render Pipeline/Simple Lit",
                "Mobile/Diffuse",
                "Legacy Shaders/Diffuse",
                "Legacy Shaders/VertexLit",
                "Unlit/Texture",
                "Semiwork/Particles Unlit No Fog",
                "Particles/Standard Unlit",
                "Sprites/Default",
                "UI/Default"
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    Shader shader = Shader.Find(candidates[i]);
                    if (shader != null && shader.isSupported)
                    {
                        _simpleShader = shader;
                        break;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Shaders/find {candidates[i]}] {e}");
                }
            }

            if (_simpleShader == null)
            {
                // Fallback: procura entre os shaders ja carregados algum Diffuse/Unlit simples.
                try
                {
                    Shader[] loaded = Resources.FindObjectsOfTypeAll<Shader>();
                    for (int i = 0; i < loaded.Length; i++)
                    {
                        Shader shader = loaded[i];
                        if (shader == null || !shader.isSupported)
                        {
                            continue;
                        }

                        string name = shader.name ?? string.Empty;
                        if (IsSkippedShaderName(name))
                        {
                            continue;
                        }

                        bool looksSimple =
                            name.IndexOf("Diffuse", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (looksSimple && HasAlbedoProperties(shader))
                        {
                            _simpleShader = shader;
                            break;
                        }
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Shaders/scan] {e}");
                }
            }

            if (_simpleShader != null)
            {
                _log?.LogInfo($"[Shaders] Shader ultra-leve selecionado: {_simpleShader.name}");
            }
            else
            {
                _log?.LogWarning("[Shaders] Nenhum shader simples suportado encontrado; a troca de materiais sera ignorada.");
            }

            return _simpleShader;
        }

        private static bool HasAlbedoProperties(Shader shader)
        {
            if (shader == null)
            {
                return false;
            }

            bool hasTexture = false;
            int count = shader.GetPropertyCount();
            for (int i = 0; i < count; i++)
            {
                string propertyName = shader.GetPropertyName(i);
                if (propertyName == "_MainTex" || propertyName == "_BaseMap")
                {
                    hasTexture = true;
                    break;
                }
            }

            return hasTexture;
        }

        private static bool ShouldReplaceShader(Shader shader, Shader simpleShader)
        {
            if (shader == null)
            {
                return false;
            }

            if (simpleShader != null && shader == simpleShader)
            {
                return false;
            }

            string name = shader.name ?? string.Empty;
            if (name.Length == 0)
            {
                return false;
            }

            if (IsSkippedShaderName(name))
            {
                return false;
            }

            // Shaders unlit ja sao leves: nao vale trocar.
            if (name.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return true;
        }

        private static bool IsSkippedShaderName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return true;
            }

            return StartsWith(name, "Hidden/") ||
                   StartsWith(name, "UI") ||
                   StartsWith(name, "Sprites/") ||
                   StartsWith(name, "TextMeshPro") ||
                   StartsWith(name, "Particles/") ||
                   StartsWith(name, "Legacy Shaders/") ||
                   StartsWith(name, "Mobile/") ||
                   StartsWith(name, "GUI/") ||
                   name.IndexOf("Particles", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool StartsWith(string value, string prefix)
        {
            return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private Material GetOrCreateReplacement(Material source, Shader simpleShader)
        {
            try
            {
                int id = source.GetInstanceID();
                if (_replacementMaterials.TryGetValue(id, out ReplacementMaterialEntry entry))
                {
                    if (entry.Source != null && entry.Source == source && entry.Replacement != null)
                    {
                        UpdateReplacementMaterial(source, entry.Replacement);
                        return entry.Replacement;
                    }

                    if (entry.Replacement != null)
                    {
                        UnityEngine.Object.Destroy(entry.Replacement);
                    }

                    _replacementMaterials.Remove(id);
                }

                Material created = new Material(simpleShader)
                {
                    name = (string.IsNullOrEmpty(source.name) ? "material" : source.name) + " [Potato]",
                    hideFlags = HideFlags.HideAndDontSave
                };
                UpdateReplacementMaterial(source, created);

                _replacementMaterials[id] = new ReplacementMaterialEntry
                {
                    Source = source,
                    Replacement = created
                };
                return created;
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[Shaders/create material] {e}");
                return null;
            }
        }

        private static void UpdateReplacementMaterial(Material source, Material replacement)
        {
            if (source == null || replacement == null)
            {
                return;
            }

            Texture mainTexture = null;
            if (source.HasProperty("_BaseMap"))
            {
                mainTexture = source.GetTexture("_BaseMap");
            }

            if (mainTexture == null && source.HasProperty("_MainTex"))
            {
                mainTexture = source.GetTexture("_MainTex");
            }

            if (mainTexture == null)
            {
                try
                {
                    mainTexture = source.mainTexture;
                }
                catch
                {
                    mainTexture = null;
                }
            }

            Color color = Color.white;
            if (source.HasProperty("_BaseColor"))
            {
                color = source.GetColor("_BaseColor");
            }
            else if (source.HasProperty("_Color"))
            {
                color = source.GetColor("_Color");
            }

            if (replacement.HasProperty("_BaseMap"))
            {
                replacement.SetTexture("_BaseMap", mainTexture);
            }
            else if (replacement.HasProperty("_MainTex"))
            {
                replacement.SetTexture("_MainTex", mainTexture);
            }

            if (replacement.HasProperty("_BaseColor"))
            {
                replacement.SetColor("_BaseColor", color);
            }
            else if (replacement.HasProperty("_Color"))
            {
                replacement.SetColor("_Color", color);
            }
        }

        private void CleanupRendererSnapshots()
        {
            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, RendererSnapshot> pair in _rendererSnapshots)
            {
                if (pair.Value.Renderer == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _rendererSnapshots.Remove(_cleanupKeys[i]);
            }
        }

        private void CleanupReplacementMaterialCache()
        {
            if (_replacementMaterials.Count == 0)
            {
                return;
            }

            _usedReplacementMaterials.Clear();
            foreach (RendererSnapshot snapshot in _rendererSnapshots.Values)
            {
                if (snapshot.Renderer == null || snapshot.AppliedMaterials == null)
                {
                    continue;
                }

                for (int i = 0; i < snapshot.AppliedMaterials.Length; i++)
                {
                    Material material = snapshot.AppliedMaterials[i];
                    if (material != null)
                    {
                        _usedReplacementMaterials.Add(material);
                    }
                }
            }

            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, ReplacementMaterialEntry> pair in _replacementMaterials)
            {
                Material replacement = pair.Value.Replacement;
                if (replacement == null)
                {
                    _cleanupKeys.Add(pair.Key);
                    continue;
                }

                if (pair.Value.Source == null && !_usedReplacementMaterials.Contains(replacement))
                {
                    UnityEngine.Object.Destroy(replacement);
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _replacementMaterials.Remove(_cleanupKeys[i]);
            }

            _usedReplacementMaterials.Clear();
        }

        private void RestoreRendererMaterials(Renderer renderer, RendererSnapshot snapshot)
        {
            if (renderer == null || snapshot == null)
            {
                return;
            }

            Material[] current = renderer.sharedMaterials;
            Material[] original = snapshot.OriginalMaterials;
            if (original == null || current == null || current.Length == 0)
            {
                return;
            }

            Material[] restored = null;
            for (int i = 0; i < current.Length; i++)
            {
                if (!IsOurMaterial(current[i]))
                {
                    continue;
                }

                if (restored == null)
                {
                    restored = (Material[])current.Clone();
                }

                restored[i] = (original != null && i < original.Length) ? original[i] : null;
            }

            if (restored != null && !MaterialArraysEqual(restored, current))
            {
                renderer.sharedMaterials = restored;
            }
        }

        /// <summary>
        /// Se um renderer foi otimizado antes de virar visual local do jogador (ex.: durante
        /// o carregamento da cena), devolve os materiais originais e solta o snapshot sem
        /// tocar em shadowCastingMode/receiveShadows, que passam a ser controlados pelo jogo.
        /// </summary>
        private void ReleaseLocalVisualSnapshot(Renderer renderer)
        {
            if (renderer == null)
            {
                return;
            }

            int id = renderer.GetInstanceID();
            if (!_rendererSnapshots.TryGetValue(id, out RendererSnapshot snapshot))
            {
                return;
            }

            _rendererSnapshots.Remove(id);
            if (snapshot.Renderer == null || snapshot.Renderer != renderer)
            {
                return;
            }

            try
            {
                RestoreRendererMaterials(renderer, snapshot);
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[Shaders/liberar visual local] {e}");
            }
        }

        private void RestoreRendererOptimizations()
        {
            if (_rendererSnapshots.Count == 0 && _replacementMaterials.Count == 0)
            {
                return;
            }

            foreach (RendererSnapshot snapshot in _rendererSnapshots.Values)
            {
                try
                {
                    Renderer renderer = snapshot.Renderer;
                    if (renderer == null)
                    {
                        continue;
                    }

                    RestoreRendererMaterials(renderer, snapshot);

                    // O visual local do jogador e controlado pelo PlayerAvatarVisuals
                    // (ShadowsOnly/On); nao sobrescrever o estado atual dele.
                    if (IsLocalPlayerVisual(renderer))
                    {
                        continue;
                    }

                    if (renderer.receiveShadows != snapshot.OriginalReceiveShadows)
                    {
                        renderer.receiveShadows = snapshot.OriginalReceiveShadows;
                    }

                    if (renderer.shadowCastingMode == ShadowCastingMode.Off &&
                        ShouldDowngradeShadowCasting(snapshot.OriginalShadowCastingMode))
                    {
                        renderer.shadowCastingMode = snapshot.OriginalShadowCastingMode;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Shaders/restore] {e}");
                }
            }

            _rendererSnapshots.Clear();
            DestroyAllReplacementMaterials();
        }

        private void DestroyAllReplacementMaterials()
        {
            foreach (ReplacementMaterialEntry entry in _replacementMaterials.Values)
            {
                if (entry.Replacement != null)
                {
                    UnityEngine.Object.Destroy(entry.Replacement);
                }
            }

            _replacementMaterials.Clear();
            _usedReplacementMaterials.Clear();
        }

        private static Material[] CloneMaterialArray(Material[] materials)
        {
            if (materials == null)
            {
                return Array.Empty<Material>();
            }

            Material[] clone = new Material[materials.Length];
            Array.Copy(materials, clone, materials.Length);
            return clone;
        }

        private static bool MaterialArraysEqual(Material[] a, Material[] b)
        {
            if (ReferenceEquals(a, b))
            {
                return true;
            }

            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        // ------------------------------------------------------------------
        // Luzes dinamicas (Point/Spot) e ReflectionProbes
        // ------------------------------------------------------------------

        private sealed class DynamicLightSnapshot
        {
            public Light Target;
            public bool OriginalEnabled;
        }

        private sealed class ReflectionProbeSnapshot
        {
            public ReflectionProbe Target;
            public bool OriginalEnabled;
        }

        private readonly Dictionary<int, DynamicLightSnapshot> _dynamicLights =
            new Dictionary<int, DynamicLightSnapshot>();
        private readonly Dictionary<int, ReflectionProbeSnapshot> _reflectionProbes =
            new Dictionary<int, ReflectionProbeSnapshot>();

        private void ApplyDynamicLights(bool disable)
        {
            if (!disable)
            {
                RestoreDynamicLights();
                return;
            }

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < lights.Length; i++)
            {
                Light light = lights[i];
                if (light == null || !light.enabled)
                {
                    continue;
                }

                if (light.type != LightType.Point && light.type != LightType.Spot)
                {
                    continue;
                }

                try
                {
                    int id = light.GetInstanceID();
                    if (!_dynamicLights.TryGetValue(id, out DynamicLightSnapshot snapshot) ||
                        snapshot.Target == null || snapshot.Target != light)
                    {
                        snapshot = new DynamicLightSnapshot
                        {
                            Target = light,
                            OriginalEnabled = light.enabled
                        };
                        _dynamicLights[id] = snapshot;
                    }

                    light.enabled = false;
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Luzes dinamicas] {e}");
                }
            }

            CleanupDynamicLightSnapshots();
        }

        private void CleanupDynamicLightSnapshots()
        {
            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, DynamicLightSnapshot> pair in _dynamicLights)
            {
                if (pair.Value.Target == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _dynamicLights.Remove(_cleanupKeys[i]);
            }
        }

        private void RestoreDynamicLights()
        {
            foreach (DynamicLightSnapshot snapshot in _dynamicLights.Values)
            {
                try
                {
                    if (snapshot.Target != null && snapshot.Target.enabled != snapshot.OriginalEnabled)
                    {
                        snapshot.Target.enabled = snapshot.OriginalEnabled;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Luzes dinamicas/restore] {e}");
                }
            }

            _dynamicLights.Clear();
        }

        private void ApplyReflectionProbes(bool disable)
        {
            if (!disable)
            {
                RestoreReflectionProbes();
                return;
            }

            ReflectionProbe[] probes = UnityEngine.Object.FindObjectsByType<ReflectionProbe>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);

            for (int i = 0; i < probes.Length; i++)
            {
                ReflectionProbe probe = probes[i];
                if (probe == null || !probe.enabled)
                {
                    continue;
                }

                try
                {
                    int id = probe.GetInstanceID();
                    if (!_reflectionProbes.TryGetValue(id, out ReflectionProbeSnapshot snapshot) ||
                        snapshot.Target == null || snapshot.Target != probe)
                    {
                        snapshot = new ReflectionProbeSnapshot
                        {
                            Target = probe,
                            OriginalEnabled = probe.enabled
                        };
                        _reflectionProbes[id] = snapshot;
                    }

                    probe.enabled = false;
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Reflexos] {e}");
                }
            }

            _cleanupKeys.Clear();
            foreach (KeyValuePair<int, ReflectionProbeSnapshot> pair in _reflectionProbes)
            {
                if (pair.Value.Target == null)
                {
                    _cleanupKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _cleanupKeys.Count; i++)
            {
                _reflectionProbes.Remove(_cleanupKeys[i]);
            }
        }

        private void RestoreReflectionProbes()
        {
            foreach (ReflectionProbeSnapshot snapshot in _reflectionProbes.Values)
            {
                try
                {
                    if (snapshot.Target != null && snapshot.Target.enabled != snapshot.OriginalEnabled)
                    {
                        snapshot.Target.enabled = snapshot.OriginalEnabled;
                    }
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Reflexos/restore] {e}");
                }
            }

            _reflectionProbes.Clear();
        }

        // ------------------------------------------------------------------
        // Luz ambiente plana (compensa as luzes dinamicas desligadas)
        // ------------------------------------------------------------------

        private bool _ambientTracked;
        private AmbientMode _ambientOriginalMode;
        private Color _ambientOriginalLight;

        private void ApplyAmbient(bool disable)
        {
            if (!disable)
            {
                RestoreAmbient();
                return;
            }

            AmbientMode currentMode = RenderSettings.ambientMode;
            Color currentLight = RenderSettings.ambientLight;

            if (!_ambientTracked)
            {
                _ambientTracked = true;
                _ambientOriginalMode = currentMode;
                _ambientOriginalLight = currentLight;
            }

            // O jogo reescreve a luz ambiente continuamente (EnvironmentDirector).
            // Nao adotamos esse valor como "original": a baseline fica a da primeira
            // aplicacao na cena e e restaurada ao desligar.
            if (currentMode != AmbientMode.Flat)
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
            }

            if (!ColorsNearlyEqual(currentLight, SurvivalAmbientLight))
            {
                RenderSettings.ambientLight = SurvivalAmbientLight;
            }
        }

        private void RestoreAmbient()
        {
            if (!_ambientTracked)
            {
                return;
            }

            AmbientMode originalMode = _ambientOriginalMode;
            Color originalLight = _ambientOriginalLight;
            _ambientTracked = false;

            if (RenderSettings.ambientMode != originalMode)
            {
                RenderSettings.ambientMode = originalMode;
            }

            if (!ColorsNearlyEqual(RenderSettings.ambientLight, originalLight))
            {
                RenderSettings.ambientLight = originalLight;
            }
        }

        private static bool ColorsNearlyEqual(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.001f &&
                   Mathf.Abs(a.g - b.g) < 0.001f &&
                   Mathf.Abs(a.b - b.b) < 0.001f &&
                   Mathf.Abs(a.a - b.a) < 0.001f;
        }

        // ------------------------------------------------------------------
        // Reforco por frame: o jogo reescreve farClipPlane e ambientLight a
        // cada frame (EnvironmentDirector), entao reaplicamos antes do render.
        // ------------------------------------------------------------------

        public void EnforceFrameOverrides()
        {
            if (!IsActive)
            {
                return;
            }

            PotatoSettings settings = _currentSettings;
            if (settings == null)
            {
                return;
            }

            if (settings.DisableDynamicLights)
            {
                try
                {
                    ApplyAmbient(true);
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Luz ambiente/frame] {e}");
                }
            }

            try
            {
                Camera main = Camera.main;
                if (main != null)
                {
                    CameraSnapshot snapshot = GetOrCreateCameraSnapshot(main);
                    if (!NearlyEqual(main.farClipPlane, SurvivalFarClipPlane))
                    {
                        main.farClipPlane = SurvivalFarClipPlane;
                    }

                    snapshot.FarClipOverridden = true;

                    if (_resolutionForceRequested)
                    {
                        ApplyMainCameraConstraints(main, false);
                    }
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[Cameras/frame] {e}");
            }

            if (_resolutionForceRequested)
            {
                try
                {
                    EnforceResolutionFrame();
                }
                catch (Exception e)
                {
                    _log?.LogDebug($"[Resolucao/frame] {e}");
                }
            }
        }

        // ------------------------------------------------------------------
        // Resolucao baixa em tela cheia esticada (ForceLowWindowRes,
        // TargetWidth/TargetHeight/FullscreenStretch + F9/F10/F11)
        // ------------------------------------------------------------------

        private bool _resolutionForceRequested;
        private bool _resolutionOverrideActive;
        private bool _resolutionTracked;
        private int _resolutionOriginalWidth;
        private int _resolutionOriginalHeight;
        private FullScreenMode _resolutionOriginalMode;

        private int _appliedResolutionWidth;
        private int _appliedResolutionHeight;
        private bool _appliedFullscreenStretch;
        private float _resolutionSettleUntil;
        private bool _exclusiveAttemptPending;
        private float _exclusiveAttemptStartedAt;

        // Depois que o driver recusa ExclusiveFullScreen em um alvo, lembramos para a sessao
        // e usamos FullScreenWindow direto (evita trocas repetidas de modo de exibicao).
        private bool _exclusiveUnsupported;

        // GraphicsManager do jogo: espelha Screen.fullScreenMode/Screen.fullScreen nos campos
        // privados windowMode/windowFullscreen para o jogo nao desfazer a resolucao forcada.
        private bool _gfxWindowApiResolved;
        private Type _gfxWindowType;
        private FieldInfo _gfxInstanceField;
        private FieldInfo _gfxWindowModeField;
        private FieldInfo _gfxWindowFullscreenField;
        private UnityEngine.Object _gfxTrackedInstance;
        private bool _gfxOriginalValid;
        private FullScreenMode _gfxOriginalWindowMode;
        private bool _gfxOriginalWindowFullscreen;

        public bool IsResolutionForcingActive => _resolutionForceRequested;

        private static int ClampTargetWidth(int width)
        {
            return Mathf.Clamp(width, 160, 3840);
        }

        private static int ClampTargetHeight(int height)
        {
            return Mathf.Clamp(height, 90, 2160);
        }

        private void ApplyLowResolution(PotatoSettings settings)
        {
            if (settings == null || !settings.ForceLowWindowRes)
            {
                RestoreLowResolution();
                return;
            }

            int width = ClampTargetWidth(settings.TargetWidth);
            int height = ClampTargetHeight(settings.TargetHeight);
            bool fullscreenStretch = settings.FullscreenStretch;

            if (!_resolutionForceRequested)
            {
                _resolutionForceRequested = true;
                _resolutionOverrideActive = false;
                _exclusiveAttemptPending = false;
                EnsureResolutionBaselineCaptured();
                RequestResolution(width, height, fullscreenStretch, true);
                return;
            }

            EnsureResolutionBaselineCaptured();

            if (!_resolutionOverrideActive ||
                width != _appliedResolutionWidth ||
                height != _appliedResolutionHeight ||
                fullscreenStretch != _appliedFullscreenStretch)
            {
                RequestResolution(width, height, fullscreenStretch, true);
                return;
            }

            EnforceResolutionFrame();
        }

        private void EnsureResolutionBaselineCaptured()
        {
            if (_resolutionTracked)
            {
                return;
            }

            _resolutionOriginalWidth = Screen.width;
            _resolutionOriginalHeight = Screen.height;
            _resolutionOriginalMode = Screen.fullScreenMode;
            _resolutionTracked = true;
        }

        private void RequestResolution(int width, int height, bool fullscreenStretch, bool log)
        {
            _appliedResolutionWidth = width;
            _appliedResolutionHeight = height;
            _appliedFullscreenStretch = fullscreenStretch;
            _resolutionOverrideActive = true;
            _exclusiveAttemptPending = false;

            FullScreenMode mode;
            if (!fullscreenStretch)
            {
                mode = FullScreenMode.Windowed;
            }
            else if (_exclusiveUnsupported)
            {
                mode = FullScreenMode.FullScreenWindow;
            }
            else
            {
                mode = FullScreenMode.ExclusiveFullScreen;
                _exclusiveAttemptPending = true;
                _exclusiveAttemptStartedAt = Time.realtimeSinceStartup;
            }

            Screen.SetResolution(width, height, mode);
            SyncGameWindowMode(mode, mode != FullScreenMode.Windowed);
            _resolutionSettleUntil = Time.realtimeSinceStartup + SurvivalResolutionSettleSeconds;

            if (log)
            {
                if (mode == FullScreenMode.ExclusiveFullScreen)
                {
                    _log?.LogInfo($"[Resolucao] Modo Sobrevivencia: tela cheia esticada {width}x{height} (ExclusiveFullScreen; fallback automatico para FullScreenWindow).");
                }
                else if (mode == FullScreenMode.FullScreenWindow)
                {
                    _log?.LogInfo($"[Resolucao] Modo Sobrevivencia: tela cheia esticada {width}x{height} (FullScreenWindow; ExclusiveFullScreen recusado pelo driver).");
                }
                else
                {
                    _log?.LogInfo($"[Resolucao] Modo Sobrevivencia: janela forcada em {width}x{height} (Windowed). F11 alterna tela cheia/janela.");
                }
            }
        }

        private void EnforceResolutionFrame()
        {
            if (!_resolutionForceRequested || !_resolutionOverrideActive || _currentSettings == null)
            {
                return;
            }

            int width = ClampTargetWidth(_currentSettings.TargetWidth);
            int height = ClampTargetHeight(_currentSettings.TargetHeight);
            bool fullscreenStretch = _currentSettings.FullscreenStretch;

            if (width != _appliedResolutionWidth ||
                height != _appliedResolutionHeight ||
                fullscreenStretch != _appliedFullscreenStretch)
            {
                RequestResolution(width, height, fullscreenStretch, true);
                return;
            }

            float now = Time.realtimeSinceStartup;

            if (_exclusiveAttemptPending)
            {
                if (now - _exclusiveAttemptStartedAt < SurvivalExclusiveCheckSeconds)
                {
                    return;
                }

                if (Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen &&
                    Screen.width == width && Screen.height == height)
                {
                    _exclusiveAttemptPending = false;
                    _log?.LogInfo($"[Resolucao] Tela cheia exclusiva aceita: {width}x{height} (ExclusiveFullScreen).");
                    SyncGameWindowMode(FullScreenMode.ExclusiveFullScreen, true);
                    return;
                }

                _exclusiveAttemptPending = false;
                _exclusiveUnsupported = true;
                _log?.LogInfo($"[Resolucao] Driver nao aceitou ExclusiveFullScreen em {width}x{height}; aplicando fallback FullScreenWindow (buffer baixo esticado em tela cheia).");
                Screen.SetResolution(width, height, FullScreenMode.FullScreenWindow);
                SyncGameWindowMode(FullScreenMode.FullScreenWindow, true);
                _resolutionSettleUntil = now + SurvivalResolutionSettleSeconds;
                return;
            }

            FullScreenMode desiredMode;
            if (!fullscreenStretch)
            {
                desiredMode = FullScreenMode.Windowed;
            }
            else if (_exclusiveUnsupported)
            {
                desiredMode = FullScreenMode.FullScreenWindow;
            }
            else
            {
                desiredMode = FullScreenMode.ExclusiveFullScreen;
            }

            bool matches =
                Screen.fullScreenMode == desiredMode &&
                Screen.width == width &&
                Screen.height == height &&
                (!fullscreenStretch || Screen.fullScreen);

            if (matches)
            {
                SyncGameWindowMode(desiredMode, fullscreenStretch);
                return;
            }

            if (now < _resolutionSettleUntil)
            {
                return;
            }

            // O jogo (GraphicsManager/FullscreenApply) ou o SO mudou a resolucao por fora.
            Screen.SetResolution(width, height, desiredMode);
            _resolutionSettleUntil = now + SurvivalResolutionSettleSeconds;
            if (fullscreenStretch && desiredMode == FullScreenMode.ExclusiveFullScreen)
            {
                _exclusiveAttemptPending = true;
                _exclusiveAttemptStartedAt = now;
            }

            _log?.LogDebug($"[Resolucao/frame] Reaplicando {width}x{height} {desiredMode} (estado atual {Screen.width}x{Screen.height} {Screen.fullScreenMode}).");
        }

        private void RestoreLowResolution()
        {
            bool wasRequested = _resolutionForceRequested || _resolutionOverrideActive;
            _resolutionForceRequested = false;
            _resolutionOverrideActive = false;
            _exclusiveAttemptPending = false;
            _appliedResolutionWidth = 0;
            _appliedResolutionHeight = 0;
            _appliedFullscreenStretch = false;
            _resolutionSettleUntil = 0f;

            RestoreCameraAspectOverrides();

            if (!wasRequested && !_resolutionTracked)
            {
                return;
            }

            try
            {
                if (_resolutionTracked && wasRequested)
                {
                    if (Screen.width != _resolutionOriginalWidth ||
                        Screen.height != _resolutionOriginalHeight ||
                        Screen.fullScreenMode != _resolutionOriginalMode)
                    {
                        Screen.SetResolution(
                            _resolutionOriginalWidth,
                            _resolutionOriginalHeight,
                            _resolutionOriginalMode);
                    }

                    _log?.LogInfo(
                        $"[Resolucao] Resolucao original restaurada ({_resolutionOriginalWidth}x{_resolutionOriginalHeight}, {_resolutionOriginalMode}).");
                }
            }
            finally
            {
                _resolutionTracked = false;
                RestoreGameWindowModeSnapshot();
            }
        }

        /// <summary>
        /// Restaura a resolucao original ao encerrar o jogo normalmente, para o Unity nao
        /// salvar a resolucao baixa forcada como preferencia da proxima execucao.
        /// </summary>
        public void RestoreResolutionOnQuit()
        {
            try
            {
                RestoreLowResolution();
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[Resolucao/quit] {e}");
            }
        }

        /// <summary>
        /// Cicla os presets 16:9 ultra-leves (320x180, 426x240, 640x360, 854x480).
        /// direction &lt; 0 volta um preset (F9), direction &gt; 0 avanca (F10).
        /// </summary>
        public bool TryCycleResolutionPreset(int direction, out int width, out int height)
        {
            width = 0;
            height = 0;

            if (!IsActive || !_resolutionForceRequested || direction == 0 || _currentSettings == null)
            {
                return false;
            }

            int currentWidth = ClampTargetWidth(_currentSettings.TargetWidth);
            int currentHeight = ClampTargetHeight(_currentSettings.TargetHeight);
            int index = FindNearestPresetIndex(currentWidth, currentHeight);
            int count = SurvivalPresetWidths.Length;
            int step = direction < 0 ? -1 : 1;
            int next = ((index + step) % count + count) % count;

            width = SurvivalPresetWidths[next];
            height = SurvivalPresetHeights[next];
            return true;
        }

        private static int FindNearestPresetIndex(int width, int height)
        {
            int bestIndex = 0;
            int bestDistance = int.MaxValue;

            for (int i = 0; i < SurvivalPresetWidths.Length; i++)
            {
                int distance = Math.Abs(SurvivalPresetWidths[i] - width) + Math.Abs(SurvivalPresetHeights[i] - height);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private void ResolveGameWindowApis()
        {
            if (_gfxWindowApiResolved)
            {
                return;
            }

            _gfxWindowApiResolved = true;
            _gfxWindowType = ReflectionHelper.FindType("GraphicsManager", "Assembly-CSharp");
            if (_gfxWindowType == null)
            {
                return;
            }

            const BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            _gfxInstanceField = _gfxWindowType.GetField("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            _gfxWindowModeField = _gfxWindowType.GetField("windowMode", instanceFlags);
            _gfxWindowFullscreenField = _gfxWindowType.GetField("windowFullscreen", instanceFlags);

            if (_gfxInstanceField == null || _gfxWindowModeField == null || _gfxWindowFullscreenField == null ||
                _gfxWindowModeField.FieldType != typeof(FullScreenMode) ||
                _gfxWindowFullscreenField.FieldType != typeof(bool))
            {
                _gfxInstanceField = null;
                _gfxWindowModeField = null;
                _gfxWindowFullscreenField = null;
            }
        }

        private void SyncGameWindowMode(FullScreenMode mode, bool fullscreen)
        {
            ResolveGameWindowApis();
            if (_gfxInstanceField == null || _gfxWindowModeField == null || _gfxWindowFullscreenField == null)
            {
                return;
            }

            try
            {
                UnityEngine.Object instance = _gfxInstanceField.GetValue(null) as UnityEngine.Object;
                if (instance == null)
                {
                    return;
                }

                if (!ReferenceEquals(_gfxTrackedInstance, instance))
                {
                    _gfxTrackedInstance = instance;
                    FullScreenMode originalMode = (FullScreenMode)_gfxWindowModeField.GetValue(instance);
                    bool originalFullscreen = (bool)_gfxWindowFullscreenField.GetValue(instance);

                    // Um GraphicsManager recem-criado ainda tem os campos no valor padrao
                    // (ExclusiveFullScreen/false) antes do primeiro UpdateAll. Nesse caso usa
                    // o estado da tela capturado na ativacao como baseline de restauracao.
                    if (originalMode == FullScreenMode.ExclusiveFullScreen && !originalFullscreen && _resolutionTracked)
                    {
                        originalMode = _resolutionOriginalMode;
                        originalFullscreen = originalMode == FullScreenMode.FullScreenWindow ||
                                             originalMode == FullScreenMode.ExclusiveFullScreen;
                    }

                    _gfxOriginalWindowMode = originalMode;
                    _gfxOriginalWindowFullscreen = originalFullscreen;
                    _gfxOriginalValid = true;
                }

                if ((FullScreenMode)_gfxWindowModeField.GetValue(instance) != mode)
                {
                    _gfxWindowModeField.SetValue(instance, mode);
                }

                if ((bool)_gfxWindowFullscreenField.GetValue(instance) != fullscreen)
                {
                    _gfxWindowFullscreenField.SetValue(instance, fullscreen);
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[Resolucao/gfx] {e}");
            }
        }

        private void RestoreGameWindowModeSnapshot()
        {
            if (_gfxTrackedInstance == null || !_gfxOriginalValid)
            {
                _gfxTrackedInstance = null;
                _gfxOriginalValid = false;
                return;
            }

            try
            {
                if (_gfxWindowModeField != null)
                {
                    _gfxWindowModeField.SetValue(_gfxTrackedInstance, _gfxOriginalWindowMode);
                }

                if (_gfxWindowFullscreenField != null)
                {
                    _gfxWindowFullscreenField.SetValue(_gfxTrackedInstance, _gfxOriginalWindowFullscreen);
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[Resolucao/gfx restore] {e}");
            }
            finally
            {
                _gfxTrackedInstance = null;
                _gfxOriginalValid = false;
            }
        }
    }
}
