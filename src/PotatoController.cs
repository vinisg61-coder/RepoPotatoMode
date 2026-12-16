using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;

namespace RepoPotatoMode
{
    /// <summary>
    /// Nucleo do modo batata: aplica e restaura configuracoes globais e coordena
    /// os downgrades por categoria (objetos, luzes, volumes, cameras e RenderTextureMain).
    /// Todo o estado alterado e guardado em snapshots para restauracao exata.
    /// </summary>
    internal sealed partial class PotatoController
    {
        private readonly ManualLogSource _log;
        private readonly HashSet<string> _loggedErrors = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<int> _cleanupKeys = new List<int>();
        private PotatoSettings _currentSettings;

        public bool IsActive { get; private set; }

        // QualitySettings / RenderSettings globais.
        private bool _mipmapTracked;
        private int _mipmapOriginal;
        private int _mipmapApplied;

        private bool _lodBiasTracked;
        private float _lodBiasOriginal;
        private float _lodBiasApplied;

        private bool _shadowsQualityTracked;
        private ShadowQuality _shadowsQualityOriginal;
        private ShadowQuality _shadowsQualityApplied;

        private bool _shadowDistanceTracked;
        private float _shadowDistanceOriginal;
        private float _shadowDistanceApplied;

        public PotatoController(ManualLogSource log)
        {
            _log = log;
        }

        public void Enable(PotatoSettings settings)
        {
            IsActive = true;
            ApplyAll(settings);
        }

        public void Disable()
        {
            IsActive = false;
            RestoreAll();
        }

        public void Apply(PotatoSettings settings)
        {
            if (!IsActive)
            {
                return;
            }

            ApplyAll(settings);
        }

        /// <summary>
        /// RenderSettings.fog e por cena; ao carregar uma nova cena o valor original deve ser recapturado.
        /// </summary>
        public void OnSceneLoaded()
        {
            _fogTracked = false;
            _ambientTracked = false;
        }

        private void ApplyAll(PotatoSettings settings)
        {
            _currentSettings = settings;

            RunSafe("RenderScale", () => ApplyRenderScale(settings.RenderScale));
            RunSafe("Resolucao da janela", () => ApplyLowResolution(settings));
            RunSafe("Configuracoes globais", () => ApplyGlobalSettings(settings));
            RunSafe("Shaders e materiais", () => ApplyRendererOptimizations(settings.ReplaceHeavyShaders));
            RunSafe("Luzes dinamicas", () => ApplyDynamicLights(settings.DisableDynamicLights));
            RunSafe("Reflexos", () => ApplyReflectionProbes(settings.DisableDynamicLights));
            RunSafe("Luz ambiente", () => ApplyAmbient(settings.DisableDynamicLights));
            RunSafe("Luzes", () => ApplyLights(settings.DisableShadows));
            RunSafe("Pos-processamento", () => ApplyPostProcessing(settings.DisablePostProcessing));
            RunSafe("Particulas e neblina", () => ApplyParticlesAndFog(settings.DisableParticlesAndFog));
            RunSafe("Cameras", ApplyCameras);
            RunSafe("URP", () => ApplyUrp(settings));
        }

        private void RestoreAll()
        {
            _currentSettings = null;

            RunSafe("RenderScale", RestoreRenderScale);
            RunSafe("Resolucao da janela", RestoreLowResolution);
            RunSafe("Configuracoes globais", RestoreGlobalSettings);
            RunSafe("Shaders e materiais", RestoreRendererOptimizations);
            RunSafe("Luzes dinamicas", RestoreDynamicLights);
            RunSafe("Reflexos", RestoreReflectionProbes);
            RunSafe("Luz ambiente", RestoreAmbient);
            RunSafe("Luzes", RestoreLights);
            RunSafe("Pos-processamento", RestorePostProcessing);
            RunSafe("Particulas e neblina", RestoreParticlesAndFog);
            RunSafe("Cameras", RestoreCameras);
            RunSafe("URP", RestoreUrp);
        }

        private void ApplyGlobalSettings(PotatoSettings settings)
        {
            ApplyMipmapLimit(Mathf.Clamp(settings.TextureMipmapLimit, 0, 6));
            ApplyLodBias(settings.LodBias);
            ApplyShadowsSetting(settings.DisableShadows);
        }

        private void RestoreGlobalSettings()
        {
            RestoreMipmapLimit();
            RestoreLodBias();
            RestoreShadowsSetting();
        }

        private void ApplyMipmapLimit(int desired)
        {
            int current = QualitySettings.globalTextureMipmapLimit;

            if (!_mipmapTracked)
            {
                _mipmapTracked = true;
                _mipmapOriginal = current;
            }
            else if (current != _mipmapApplied)
            {
                // O jogo alterou o valor por fora: atualiza a baseline para restaurar o valor certo depois.
                _mipmapOriginal = current;
            }

            _mipmapApplied = desired;
            if (current != desired)
            {
                QualitySettings.globalTextureMipmapLimit = desired;
            }
        }

        private void RestoreMipmapLimit()
        {
            if (!_mipmapTracked)
            {
                return;
            }

            int original = _mipmapOriginal;
            _mipmapTracked = false;
            if (QualitySettings.globalTextureMipmapLimit != original)
            {
                QualitySettings.globalTextureMipmapLimit = original;
            }
        }

        private void ApplyLodBias(float configured)
        {
            // O Unity 6 documenta 0.1 como minimo do lodBias global. O cfg aceita 0.05,
            // mas o valor efetivamente aplicado nunca fica abaixo de 0.1.
            float desired = Mathf.Clamp(configured, 0.1f, 2f);
            float current = QualitySettings.lodBias;

            if (!_lodBiasTracked)
            {
                _lodBiasTracked = true;
                _lodBiasOriginal = current;
            }
            else if (!NearlyEqual(current, _lodBiasApplied))
            {
                _lodBiasOriginal = current;
            }

            _lodBiasApplied = desired;
            if (!NearlyEqual(current, desired))
            {
                QualitySettings.lodBias = desired;
            }
        }

        private void RestoreLodBias()
        {
            if (!_lodBiasTracked)
            {
                return;
            }

            float original = _lodBiasOriginal;
            _lodBiasTracked = false;
            if (!NearlyEqual(QualitySettings.lodBias, original))
            {
                QualitySettings.lodBias = original;
            }
        }

        private void ApplyShadowsSetting(bool disable)
        {
            if (!disable)
            {
                RestoreShadowsSetting();
                return;
            }

            ShadowQuality currentQuality = QualitySettings.shadows;
            if (!_shadowsQualityTracked)
            {
                _shadowsQualityTracked = true;
                _shadowsQualityOriginal = currentQuality;
            }
            else if (currentQuality != _shadowsQualityApplied)
            {
                _shadowsQualityOriginal = currentQuality;
            }

            _shadowsQualityApplied = ShadowQuality.Disable;
            if (currentQuality != ShadowQuality.Disable)
            {
                QualitySettings.shadows = ShadowQuality.Disable;
            }

            float currentDistance = QualitySettings.shadowDistance;
            if (!_shadowDistanceTracked)
            {
                _shadowDistanceTracked = true;
                _shadowDistanceOriginal = currentDistance;
            }
            else if (!NearlyEqual(currentDistance, _shadowDistanceApplied))
            {
                // GraphicsManager/SpectateCamera alteram shadowDistance com frequencia.
                _shadowDistanceOriginal = currentDistance;
            }

            _shadowDistanceApplied = 0f;
            if (!NearlyEqual(currentDistance, 0f))
            {
                QualitySettings.shadowDistance = 0f;
            }
        }

        private void RestoreShadowsSetting()
        {
            if (_shadowsQualityTracked)
            {
                ShadowQuality original = _shadowsQualityOriginal;
                _shadowsQualityTracked = false;
                if (QualitySettings.shadows != original)
                {
                    QualitySettings.shadows = original;
                }
            }

            if (_shadowDistanceTracked)
            {
                float original = _shadowDistanceOriginal;
                _shadowDistanceTracked = false;
                if (!NearlyEqual(QualitySettings.shadowDistance, original))
                {
                    QualitySettings.shadowDistance = original;
                }
            }
        }

        private static bool NearlyEqual(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.001f;
        }

        private void RunSafe(string area, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                LogFailureOnce(area, e);
            }
        }

        private void LogFailureOnce(string area, Exception e)
        {
            if (_loggedErrors.Add(area))
            {
                _log?.LogWarning($"[{area}] Falha isolada (categoria ignorada): {e.GetType().Name}: {e.Message}");
            }

            _log?.LogDebug($"[{area}] {e}");
        }
    }
}
