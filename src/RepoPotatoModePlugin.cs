using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RepoPotatoMode
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class RepoPotatoModePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.repopotato.potatomode";
        public const string PluginName = "Repo Potato Mode";
        public const string PluginVersion = "1.0.0";

        private const float NoticeDuration = 2f;
        private const float NoticeFadeDuration = 0.35f;
        private const string ConfigFileName = "RepoPotatoMode.cfg";

        private ConfigFile _config;
        private string _configPath;
        private DateTime _lastConfigWriteUtc;
        private ConfigEntry<bool> _enabledOnStartup;
        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private ConfigEntry<int> _textureMipmapLimit;
        private ConfigEntry<float> _lodBias;
        private ConfigEntry<bool> _disableShadows;
        private ConfigEntry<bool> _disablePostProcessing;
        private ConfigEntry<bool> _disableParticlesAndFog;
        private ConfigEntry<float> _renderScale;
        private ConfigEntry<bool> _replaceHeavyShaders;
        private ConfigEntry<bool> _disableDynamicLights;
        private ConfigEntry<bool> _forceLowWindowRes;
        private ConfigEntry<int> _targetWidth;
        private ConfigEntry<int> _targetHeight;
        private ConfigEntry<bool> _fullscreenStretch;

        private PotatoController _controller;
        private bool _active;
        private bool _quitting;

        private readonly HashSet<string> _loggedErrors = new HashSet<string>(StringComparer.Ordinal);

        private string _noticeText;
        private float _noticeUntil;
        private GUIStyle _noticeStyle;
        private Texture2D _noticeTexture;

        private void Awake()
        {
            BindConfig();
            _controller = new PotatoController(Logger);

            SceneManager.sceneLoaded += OnSceneLoaded;
            Camera.onPreCull += OnCameraPreCull;

            // O Chainloader executa o Awake durante a inicializacao estatica do Application,
            // antes de os bindings nativos de cena (RenderSettings, cameras etc.) estarem prontos.
            // Por isso o primeiro downgrade so e aplicado depois do primeiro frame.
            StartCoroutine(InitialApplyRoutine());
            StartCoroutine(PeriodicApplyLoop());
        }

        private IEnumerator InitialApplyRoutine()
        {
            yield return null;

            if (_enabledOnStartup != null && _enabledOnStartup.Value)
            {
                SetPotatoMode(true, false);
                if (_active && isActiveAndEnabled)
                {
                    StartCoroutine(ReapplyAfterSceneLoad());
                }
            }
            else
            {
                Logger.LogInfo("Potato Mode iniciado desligado (EnabledOnStartup=false). Pressione a tecla de toggle para ativar.");
            }
        }

        private void BindConfig()
        {
            // O Config padrao do BaseUnityPlugin usa "<GUID>.cfg"; aqui usamos explicitamente
            // BepInEx\config\RepoPotatoMode.cfg, conforme documentado no README.
            _configPath = Path.Combine(Paths.ConfigPath, ConfigFileName);
            _config = new ConfigFile(_configPath, true, Info.Metadata)
            {
                SaveOnConfigSet = true
            };

            _enabledOnStartup = _config.Bind(
                "General",
                "EnabledOnStartup",
                true,
                "Ativa o Potato Mode automaticamente ao iniciar o jogo.");

            _toggleKey = _config.Bind(
                "General",
                "ToggleKey",
                new KeyboardShortcut(KeyCode.F8),
                "Tecla que liga/desliga o Potato Mode em tempo real.");

            _textureMipmapLimit = _config.Bind(
                "Graphics",
                "TextureMipmapLimit",
                5,
                new ConfigDescription(
                    "Limite global de mipmaps das texturas (0 = resolucao cheia, 6 = mais borrado).",
                    new AcceptableValueRange<int>(0, 6)));

            _lodBias = _config.Bind(
                "Graphics",
                "LodBias",
                0.05f,
                new ConfigDescription(
                    "Vies global de LOD. Valores menores trocam para LODs mais simples antes (o Unity 6 aplica no minimo 0.1).",
                    new AcceptableValueRange<float>(0.05f, 2f)));

            _disableShadows = _config.Bind(
                "Graphics",
                "DisableShadows",
                true,
                "Desliga sombras globalmente, nas luzes e nos volumes de pos-processamento.");

            _disablePostProcessing = _config.Bind(
                "Graphics",
                "DisablePostProcessing",
                true,
                "Desliga pos-processamento (PPv2/URP), volumes e efeitos de camera associados.");

            _disableParticlesAndFog = _config.Bind(
                "Graphics",
                "DisableParticlesAndFog",
                true,
                "Desliga a emissao/renderizacao de particulas e a neblina (fog) da cena.");

            _renderScale = _config.Bind(
                "Graphics",
                "RenderScale",
                0.25f,
                new ConfigDescription(
                    "Escala da resolucao interna de renderizacao (0.25 = 25%, 1.0 = 100%).",
                    new AcceptableValueRange<float>(0.25f, 1f)));

            _replaceHeavyShaders = _config.Bind(
                "Graphics",
                "ReplaceHeavyShaders",
                true,
                "Modo Sobrevivencia / HD 2000: troca shaders pesados por um shader ultra-leve (textura + cor) e desliga receiveShadows/shadowCastingMode dos renderers.");

            _disableDynamicLights = _config.Bind(
                "Graphics",
                "DisableDynamicLights",
                true,
                "Modo Sobrevivencia / HD 2000: desliga todas as luzes Point/Spot e ReflectionProbes e forca luz ambiente plana (0.55, 0.55, 0.55).");

            _forceLowWindowRes = _config.Bind(
                "Graphics",
                "ForceLowWindowRes",
                true,
                "Modo Sobrevivencia / HD 2000: forca a resolucao baixa TargetWidth x TargetHeight. Com FullscreenStretch=true usa tela cheia esticada (ExclusiveFullScreen, fallback FullScreenWindow). F9/F10 ciclam presets 16:9 e F11 alterna tela cheia/janela.");

            _targetWidth = _config.Bind(
                "Graphics",
                "TargetWidth",
                640,
                new ConfigDescription(
                    "Largura alvo da resolucao baixa (tela cheia esticada ou janela). Padrao 640 (16:9 com altura 360). Ex.: 320, 426, 640, 800, 854.",
                    new AcceptableValueRange<int>(160, 3840)));

            _targetHeight = _config.Bind(
                "Graphics",
                "TargetHeight",
                360,
                new ConfigDescription(
                    "Altura alvo da resolucao baixa (tela cheia esticada ou janela). Padrao 360 (16:9 com largura 640). Ex.: 180, 240, 360, 450, 480.",
                    new AcceptableValueRange<int>(90, 2160)));

            _fullscreenStretch = _config.Bind(
                "Graphics",
                "FullscreenStretch",
                true,
                "Tela cheia esticada real: aplica TargetWidth x TargetHeight em FullScreenMode.ExclusiveFullScreen (fallback FullScreenWindow se o driver nao aceitar), sem FSR/pos-processamento e sem faixas pretas. F11 alterna com modo janela (false = janela em TargetWidth x TargetHeight).");

            // Garante que o arquivo exista ja na primeira execucao.
            _config.Save();
            RememberConfigWriteTime();
        }

        private void RememberConfigWriteTime()
        {
            try
            {
                _lastConfigWriteUtc = File.Exists(_configPath)
                    ? File.GetLastWriteTimeUtc(_configPath)
                    : DateTime.MinValue;
            }
            catch (Exception e)
            {
                LogErrorOnce("ConfigWatcher", e);
            }
        }

        /// <summary>
        /// O BepInEx 5 nao monitora o cfg em disco sozinho; verificamos o timestamp a cada
        /// ciclo de 2 s e recarregamos para que edicoes no arquivo valham sem reiniciar.
        /// </summary>
        private void ReloadConfigIfChanged()
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath))
                {
                    return;
                }

                DateTime stamp = File.GetLastWriteTimeUtc(_configPath);
                if (stamp == _lastConfigWriteUtc)
                {
                    return;
                }

                _config.Reload();
                // O Reload pode regravar o arquivo normalizado; atualiza o timestamp depois
                // para nao disparar uma recarga extra no proximo ciclo.
                _lastConfigWriteUtc = File.Exists(_configPath)
                    ? File.GetLastWriteTimeUtc(_configPath)
                    : stamp;
                Logger.LogInfo("RepoPotatoMode.cfg alterado em disco: configuracao recarregada.");
            }
            catch (Exception e)
            {
                LogErrorOnce("ConfigWatcher", e);
            }
        }

        private PotatoSettings ReadSettings()
        {
            return new PotatoSettings
            {
                TextureMipmapLimit = _textureMipmapLimit.Value,
                LodBias = _lodBias.Value,
                DisableShadows = _disableShadows.Value,
                DisablePostProcessing = _disablePostProcessing.Value,
                DisableParticlesAndFog = _disableParticlesAndFog.Value,
                RenderScale = _renderScale.Value,
                ReplaceHeavyShaders = _replaceHeavyShaders.Value,
                DisableDynamicLights = _disableDynamicLights.Value,
                ForceLowWindowRes = _forceLowWindowRes.Value,
                TargetWidth = _targetWidth.Value,
                TargetHeight = _targetHeight.Value,
                FullscreenStretch = _fullscreenStretch.Value
            };
        }

        private void Update()
        {
            try
            {
                if (_toggleKey != null && _toggleKey.Value.IsDown())
                {
                    SetPotatoMode(!_active, true);
                    return;
                }

                if (_active && _controller != null)
                {
                    if (Input.GetKeyDown(KeyCode.F9))
                    {
                        CycleResolutionPreset(-1);
                    }
                    else if (Input.GetKeyDown(KeyCode.F10))
                    {
                        CycleResolutionPreset(1);
                    }
                    else if (Input.GetKeyDown(KeyCode.F11))
                    {
                        ToggleFullscreenStretch();
                    }
                }
            }
            catch (Exception e)
            {
                LogErrorOnce("ToggleKey", e);
            }
        }

        private void LateUpdate()
        {
            if (!_active || _controller == null)
            {
                return;
            }

            try
            {
                _controller.EnforceFrameOverrides();
            }
            catch (Exception e)
            {
                LogErrorOnce("LateUpdate", e);
            }
        }

        private void OnCameraPreCull(Camera cam)
        {
            if (!_active || _controller == null)
            {
                return;
            }

            try
            {
                if (cam != null && cam == Camera.main)
                {
                    _controller.EnforceFrameOverrides();
                }
            }
            catch (Exception e)
            {
                LogErrorOnce("PreCull", e);
            }
        }

        private void CycleResolutionPreset(int direction)
        {
            if (!_controller.TryCycleResolutionPreset(direction, out int width, out int height))
            {
                return;
            }

            // Presets 16:9 ultra-leves sempre em tela cheia esticada; salvos no .cfg.
            _targetWidth.Value = width;
            _targetHeight.Value = height;
            _fullscreenStretch.Value = true;
            SaveConfigFromShortcut();
            ReapplyControllerNow();

            ShowNotice($"[Potato Mode] TELA CHEIA ESTICADA: {width}x{height} (F9/F10 ciclam, F11 janela)");
        }

        private void ToggleFullscreenStretch()
        {
            if (!_controller.IsResolutionForcingActive)
            {
                return;
            }

            bool next = !_fullscreenStretch.Value;
            _fullscreenStretch.Value = next;
            SaveConfigFromShortcut();
            ReapplyControllerNow();

            int width = _targetWidth.Value;
            int height = _targetHeight.Value;
            ShowNotice(next
                ? $"[Potato Mode] TELA CHEIA ESTICADA: {width}x{height} (F11 alterna)"
                : $"[Potato Mode] MODO JANELA: {width}x{height} (F11 alterna)");
        }

        private void SaveConfigFromShortcut()
        {
            try
            {
                _config.Save();
                RememberConfigWriteTime();
            }
            catch (Exception e)
            {
                LogErrorOnce("ConfigSave", e);
            }
        }

        private void ReapplyControllerNow()
        {
            if (!_active || _controller == null)
            {
                return;
            }

            try
            {
                _controller.Apply(ReadSettings());
            }
            catch (Exception e)
            {
                LogErrorOnce("Reapply", e);
            }
        }

        private void SetPotatoMode(bool enable, bool showNotice)
        {
            try
            {
                if (enable)
                {
                    _active = true;
                    _controller.Enable(ReadSettings());
                }
                else
                {
                    _active = false;
                    _controller.Disable();
                }

                if (showNotice)
                {
                    ShowNotice(enable
                        ? "[Potato Mode] ATIVADO - pressione a tecla de toggle para desligar"
                        : "[Potato Mode] DESATIVADO - graficos originais restaurados");
                }

                Logger.LogInfo(enable
                    ? "Potato Mode ATIVADO (downgrade grafico aplicado)."
                    : "Potato Mode DESATIVADO (valores originais restaurados).");
            }
            catch (Exception e)
            {
                LogErrorOnce("SetPotatoMode", e);
            }
        }

        private void ReapplyIfActive()
        {
            if (!_active)
            {
                return;
            }

            try
            {
                _controller.Apply(ReadSettings());
            }
            catch (Exception e)
            {
                LogErrorOnce("Reapply", e);
            }
        }

        private IEnumerator PeriodicApplyLoop()
        {
            WaitForSecondsRealtime wait = new WaitForSecondsRealtime(2f);

            while (true)
            {
                yield return wait;
                ReloadConfigIfChanged();
                if (_active)
                {
                    ReapplyIfActive();
                }
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!_active)
            {
                return;
            }

            try
            {
                // Apenas invalida snapshots dependentes de cena; o downgrade em si roda
                // depois que os objetos da nova cena executaram Awake/Start.
                _controller.OnSceneLoaded();

                if (isActiveAndEnabled)
                {
                    StartCoroutine(ReapplyAfterSceneLoad());
                }
            }
            catch (Exception e)
            {
                LogErrorOnce("SceneLoaded", e);
            }
        }

        private IEnumerator ReapplyAfterSceneLoad()
        {
            // Espera Awake/Start dos objetos da nova cena.
            yield return null;
            if (_active)
            {
                ReapplyIfActive();
            }

            // O GraphicsManager do jogo aplica os ajustes graficos ~1s apos carregar a cena.
            yield return new WaitForSecondsRealtime(1.25f);
            if (_active)
            {
                ReapplyIfActive();
            }
        }

        private void ShowNotice(string text)
        {
            _noticeText = text;
            _noticeUntil = Time.unscaledTime + NoticeDuration;
        }

        private void OnGUI()
        {
            try
            {
                float remaining = _noticeUntil - Time.unscaledTime;
                if (remaining <= 0f || string.IsNullOrEmpty(_noticeText))
                {
                    return;
                }

                EnsureNoticeResources();

                float alpha = Mathf.Clamp01(remaining / NoticeFadeDuration);
                Vector2 textSize = _noticeStyle.CalcSize(new GUIContent(_noticeText));
                float width = Mathf.Min(Screen.width - 24f, Mathf.Max(220f, textSize.x + 24f));
                float height = 28f;
                Rect rect = new Rect(12f, 12f, Mathf.Max(60f, width), height);

                Color previousColor = GUI.color;

                GUI.color = new Color(0.04f, 0.04f, 0.04f, 0.72f * alpha);
                GUI.DrawTexture(rect, _noticeTexture, ScaleMode.StretchToFill);

                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(rect, _noticeText, _noticeStyle);

                GUI.color = previousColor;
            }
            catch (Exception e)
            {
                LogErrorOnce("OnGUI", e);
            }
        }

        private void EnsureNoticeResources()
        {
            if (_noticeStyle == null)
            {
                _noticeStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(10, 10, 4, 4),
                    wordWrap = false
                };
                _noticeStyle.normal.textColor = new Color(1f, 0.86f, 0.35f, 1f);
            }

            if (_noticeTexture == null)
            {
                _noticeTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    name = "RepoPotatoMode_NoticeBackground"
                };
                _noticeTexture.SetPixel(0, 0, Color.white);
                _noticeTexture.Apply();
            }
        }

        private void LogErrorOnce(string area, Exception e)
        {
            if (_loggedErrors.Add(area))
            {
                Logger.LogWarning($"[{area}] Falha isolada (o mod continua ativo): {e.GetType().Name}: {e.Message}");
            }

            Logger.LogDebug($"[{area}] {e}");
        }

        private void OnApplicationQuit()
        {
            _quitting = true;

            if (_controller != null)
            {
                try
                {
                    _controller.RestoreResolutionOnQuit();
                }
                catch (Exception e)
                {
                    LogErrorOnce("RestoreResolutionOnQuit", e);
                }
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Camera.onPreCull -= OnCameraPreCull;
            StopAllCoroutines();

            if (!_quitting && _controller != null)
            {
                try
                {
                    _controller.Disable();
                }
                catch (Exception e)
                {
                    LogErrorOnce("RestoreOnDestroy", e);
                }
            }

            if (_noticeTexture != null)
            {
                Destroy(_noticeTexture);
                _noticeTexture = null;
            }
        }
    }
}
