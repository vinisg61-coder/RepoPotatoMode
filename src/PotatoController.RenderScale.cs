using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace RepoPotatoMode
{
    internal sealed partial class PotatoController
    {
        // ------------------------------------------------------------------
        // RenderTextureMain (R.E.P.O. / Built-in): controla a resolucao interna real
        // ------------------------------------------------------------------

        private bool _renderTextureApiResolved;
        private Type _renderTextureType;
        private FieldInfo _rtInstanceField;
        private FieldInfo _rtOriginalWidthField;
        private FieldInfo _rtOriginalHeightField;
        private FieldInfo _rtLargeWidthField;
        private FieldInfo _rtLargeHeightField;
        private FieldInfo _rtMediumWidthField;
        private FieldInfo _rtMediumHeightField;
        private FieldInfo _rtSmallWidthField;
        private FieldInfo _rtSmallHeightField;
        private MethodInfo _rtResetMethod;

        private bool _dataDirectorApiResolved;
        private FieldInfo _dataDirectorInstanceField;
        private MethodInfo _dataDirectorFetchMethod;
        private object _renderSizeSettingValue;

        private UnityEngine.Object _rtInstance;
        private bool _rtBaselineValid;
        private float _rtBaselineWidth;
        private float _rtBaselineHeight;
        private float _rtAppliedScale = 1f;

        // ------------------------------------------------------------------
        // UniversalRenderPipelineAsset (URP): renderScale
        // ------------------------------------------------------------------

        private bool _urpAssetApiResolved;
        private Type _urpAssetType;
        private PropertyInfo _urpRenderScaleProperty;
        private FieldInfo _urpRenderScaleField;
        private UnityEngine.Object _urpAsset;
        private bool _urpAssetOriginalValid;
        private float _urpAssetOriginalScale = 1f;

        private void ResolveRenderTextureApi()
        {
            if (_renderTextureApiResolved)
            {
                return;
            }

            _renderTextureApiResolved = true;
            _renderTextureType = ReflectionHelper.FindType("RenderTextureMain", "Assembly-CSharp");
            if (_renderTextureType == null)
            {
                return;
            }

            const BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            _rtInstanceField = _renderTextureType.GetField("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            _rtOriginalWidthField = _renderTextureType.GetField("textureWidthOriginal", instanceFlags);
            _rtOriginalHeightField = _renderTextureType.GetField("textureHeightOriginal", instanceFlags);
            _rtResetMethod = _renderTextureType.GetMethod("ResetResolution", BindingFlags.Instance | BindingFlags.Public);

            _rtLargeWidthField = _renderTextureType.GetField("textureWidthLarge", instanceFlags);
            _rtLargeHeightField = _renderTextureType.GetField("textureHeightLarge", instanceFlags);
            _rtMediumWidthField = _renderTextureType.GetField("textureWidthMedium", instanceFlags);
            _rtMediumHeightField = _renderTextureType.GetField("textureHeightMedium", instanceFlags);
            _rtSmallWidthField = _renderTextureType.GetField("textureWidthSmall", instanceFlags);
            _rtSmallHeightField = _renderTextureType.GetField("textureHeightSmall", instanceFlags);

            if (_rtInstanceField == null || _rtOriginalWidthField == null || _rtOriginalHeightField == null || _rtResetMethod == null)
            {
                _rtInstanceField = null;
                _rtOriginalWidthField = null;
                _rtOriginalHeightField = null;
                _rtResetMethod = null;
                _log?.LogDebug("[RenderScale] RenderTextureMain sem os membros esperados; usando apenas fallback URP.");
            }
        }

        private void ResolveDataDirectorApi()
        {
            if (_dataDirectorApiResolved)
            {
                return;
            }

            _dataDirectorApiResolved = true;
            Type dataDirectorType = ReflectionHelper.FindType("DataDirector", "Assembly-CSharp");
            if (dataDirectorType == null)
            {
                return;
            }

            _dataDirectorInstanceField = dataDirectorType.GetField("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Type settingEnum = dataDirectorType.GetNestedType("Setting", BindingFlags.Public | BindingFlags.NonPublic);
            if (_dataDirectorInstanceField == null || settingEnum == null || !settingEnum.IsEnum)
            {
                ResetDataDirectorApi();
                return;
            }

            _dataDirectorFetchMethod = dataDirectorType.GetMethod(
                "SettingValueFetch",
                BindingFlags.Instance | BindingFlags.Public,
                null,
                new[] { settingEnum },
                null);

            if (_dataDirectorFetchMethod == null)
            {
                ResetDataDirectorApi();
                return;
            }

            try
            {
                _renderSizeSettingValue = Enum.Parse(settingEnum, "RenderSize");
            }
            catch
            {
                _renderSizeSettingValue = null;
            }

            if (_renderSizeSettingValue == null)
            {
                ResetDataDirectorApi();
            }
        }

        private void ResetDataDirectorApi()
        {
            _dataDirectorInstanceField = null;
            _dataDirectorFetchMethod = null;
            _renderSizeSettingValue = null;
        }

        /// <summary>
        /// Le a resolucao "cheia" que o jogo considera original (Large/Medium/Small conforme o
        /// ajuste RenderSize do DataDirector). Se algo mudar no jogo, retorna false e o controller
        /// usa a baseline capturada heuristicamente.
        /// </summary>
        private bool TryGetCanonicalRenderSize(out float width, out float height)
        {
            width = 0f;
            height = 0f;

            if (_rtInstance == null || _dataDirectorInstanceField == null ||
                _dataDirectorFetchMethod == null || _renderSizeSettingValue == null)
            {
                return false;
            }

            try
            {
                UnityEngine.Object dataDirector = _dataDirectorInstanceField.GetValue(null) as UnityEngine.Object;
                if (dataDirector == null)
                {
                    return false;
                }

                object result = _dataDirectorFetchMethod.Invoke(dataDirector, new[] { _renderSizeSettingValue });
                if (!(result is int))
                {
                    return false;
                }

                int renderSizeSetting = (int)result;
                FieldInfo widthField;
                FieldInfo heightField;

                switch (renderSizeSetting)
                {
                    case 0:
                        widthField = _rtLargeWidthField;
                        heightField = _rtLargeHeightField;
                        break;
                    case 1:
                        widthField = _rtMediumWidthField;
                        heightField = _rtMediumHeightField;
                        break;
                    case 2:
                        widthField = _rtSmallWidthField;
                        heightField = _rtSmallHeightField;
                        break;
                    default:
                        return false;
                }

                if (widthField == null || heightField == null)
                {
                    return false;
                }

                float w = Convert.ToSingle(widthField.GetValue(_rtInstance));
                float h = Convert.ToSingle(heightField.GetValue(_rtInstance));
                if (w <= 0.01f || h <= 0.01f)
                {
                    return false;
                }

                width = w;
                height = h;
                return true;
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[RenderScale/canonical] {e}");
                return false;
            }
        }

        private void ApplyRenderScale(float renderScale)
        {
            ResolveRenderTextureApi();
            ResolveDataDirectorApi();

            if (_renderTextureType == null || _rtInstanceField == null ||
                _rtOriginalWidthField == null || _rtOriginalHeightField == null || _rtResetMethod == null)
            {
                return;
            }

            float scale = Mathf.Clamp(renderScale, 0.25f, 1f);

            UnityEngine.Object currentInstance = null;
            try
            {
                currentInstance = _rtInstanceField.GetValue(null) as UnityEngine.Object;
            }
            catch
            {
                currentInstance = null;
            }

            // A instancia rastreada pode ter sido destruida ao trocar de cena.
            if (!ReferenceEquals(_rtInstance, null) && _rtInstance == null)
            {
                _rtInstance = null;
                _rtBaselineValid = false;
                _rtAppliedScale = 1f;
            }

            if (currentInstance == null)
            {
                return;
            }

            if (!ReferenceEquals(_rtInstance, currentInstance))
            {
                _rtInstance = currentInstance;
                _rtBaselineValid = false;
                _rtAppliedScale = 1f;
            }

            float currentWidth = Convert.ToSingle(_rtOriginalWidthField.GetValue(_rtInstance));
            float currentHeight = Convert.ToSingle(_rtOriginalHeightField.GetValue(_rtInstance));

            // Ainda nao inicializado (Start do RenderTextureMain roda depois do sceneLoaded).
            if (currentWidth <= 0.01f || currentHeight <= 0.01f)
            {
                return;
            }

            if (TryGetCanonicalRenderSize(out float canonicalWidth, out float canonicalHeight))
            {
                _rtBaselineWidth = canonicalWidth;
                _rtBaselineHeight = canonicalHeight;
                _rtBaselineValid = true;
            }
            else if (!_rtBaselineValid)
            {
                _rtBaselineWidth = currentWidth;
                _rtBaselineHeight = currentHeight;
                _rtBaselineValid = true;
            }
            else
            {
                float expectedWidth = _rtBaselineWidth * _rtAppliedScale;
                float expectedHeight = _rtBaselineHeight * _rtAppliedScale;
                bool isOurScaledValue = NearlyEqual(currentWidth, expectedWidth) && NearlyEqual(currentHeight, expectedHeight);
                bool isBaselineValue = NearlyEqual(currentWidth, _rtBaselineWidth) && NearlyEqual(currentHeight, _rtBaselineHeight);

                if (!isOurScaledValue && !isBaselineValue)
                {
                    // O jogo trocou a resolucao base por fora: adota como nova baseline.
                    _rtBaselineWidth = currentWidth;
                    _rtBaselineHeight = currentHeight;
                }
            }

            _rtAppliedScale = scale;
            float targetWidth = _rtBaselineWidth * scale;
            float targetHeight = _rtBaselineHeight * scale;

            // So recria a RenderTexture quando necessario. Overrides temporarios do jogo
            // (ChangeResolution com textureResetTimer) sao respeitados pelo proprio Update().
            if (!NearlyEqual(currentWidth, targetWidth) || !NearlyEqual(currentHeight, targetHeight))
            {
                _rtOriginalWidthField.SetValue(_rtInstance, targetWidth);
                _rtOriginalHeightField.SetValue(_rtInstance, targetHeight);
                _rtResetMethod.Invoke(_rtInstance, null);
            }
        }

        private void RestoreRenderScale()
        {
            try
            {
                ResolveRenderTextureApi();
                ResolveDataDirectorApi();

                if (_rtInstance == null || _rtInstanceField == null ||
                    _rtOriginalWidthField == null || _rtOriginalHeightField == null || _rtResetMethod == null)
                {
                    return;
                }

                float baselineWidth = 0f;
                float baselineHeight = 0f;
                bool hasBaseline;

                if (TryGetCanonicalRenderSize(out baselineWidth, out baselineHeight))
                {
                    hasBaseline = true;
                }
                else if (_rtBaselineValid)
                {
                    baselineWidth = _rtBaselineWidth;
                    baselineHeight = _rtBaselineHeight;
                    hasBaseline = true;
                }
                else
                {
                    hasBaseline = false;
                }

                if (hasBaseline && baselineWidth > 0.01f && baselineHeight > 0.01f)
                {
                    _rtOriginalWidthField.SetValue(_rtInstance, baselineWidth);
                    _rtOriginalHeightField.SetValue(_rtInstance, baselineHeight);
                    _rtResetMethod.Invoke(_rtInstance, null);
                }
            }
            finally
            {
                _rtInstance = null;
                _rtBaselineValid = false;
                _rtAppliedScale = 1f;
            }
        }

        // ------------------------------------------------------------------
        // URP renderScale
        // ------------------------------------------------------------------

        private void ResolveUrpAssetApi()
        {
            if (_urpAssetApiResolved)
            {
                return;
            }

            _urpAssetApiResolved = true;
            _urpAssetType = ReflectionHelper.FindType(
                "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset",
                "Unity.RenderPipelines.Universal.Runtime");

            if (_urpAssetType == null)
            {
                return;
            }

            _urpRenderScaleProperty = _urpAssetType.GetProperty("renderScale", BindingFlags.Instance | BindingFlags.Public);
            if (_urpRenderScaleProperty != null &&
                (!_urpRenderScaleProperty.CanRead || !_urpRenderScaleProperty.CanWrite ||
                 _urpRenderScaleProperty.PropertyType != typeof(float)))
            {
                _urpRenderScaleProperty = null;
            }

            if (_urpRenderScaleProperty == null)
            {
                _urpRenderScaleField = _urpAssetType.GetField("m_RenderScale", BindingFlags.Instance | BindingFlags.NonPublic);
                if (_urpRenderScaleField != null && _urpRenderScaleField.FieldType != typeof(float))
                {
                    _urpRenderScaleField = null;
                }
            }
        }

        private bool TryReadUrpAssetScale(UnityEngine.Object asset, out float value)
        {
            value = 0f;
            if (asset == null)
            {
                return false;
            }

            try
            {
                if (_urpRenderScaleProperty != null)
                {
                    value = (float)_urpRenderScaleProperty.GetValue(asset, null);
                    return true;
                }

                if (_urpRenderScaleField != null)
                {
                    value = (float)_urpRenderScaleField.GetValue(asset);
                    return true;
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[URP/asset/read] {e}");
            }

            return false;
        }

        private bool TryWriteUrpAssetScale(UnityEngine.Object asset, float value)
        {
            if (asset == null)
            {
                return false;
            }

            try
            {
                if (_urpRenderScaleProperty != null)
                {
                    _urpRenderScaleProperty.SetValue(asset, value, null);
                    return true;
                }

                if (_urpRenderScaleField != null)
                {
                    _urpRenderScaleField.SetValue(asset, value);
                    return true;
                }
            }
            catch (Exception e)
            {
                _log?.LogDebug($"[URP/asset/write] {e}");
            }

            return false;
        }

        private void ApplyUrpAssetRenderScale(float renderScale)
        {
            ResolveUrpAssetApi();
            if (_urpAssetType == null)
            {
                return;
            }

            UnityEngine.Object currentAsset = null;
            try
            {
                currentAsset = GraphicsSettings.currentRenderPipeline;
            }
            catch
            {
                currentAsset = null;
            }

            if (currentAsset != null && !_urpAssetType.IsInstanceOfType(currentAsset))
            {
                // Pipeline atual nao e URP.
                currentAsset = null;
            }

            if (_urpAsset != null && !ReferenceEquals(_urpAsset, currentAsset))
            {
                RestoreUrpAssetInternal();
            }

            if (currentAsset == null)
            {
                _urpAsset = null;
                _urpAssetOriginalValid = false;
                return;
            }

            if (!ReferenceEquals(_urpAsset, currentAsset) || !_urpAssetOriginalValid)
            {
                _urpAsset = currentAsset;
                _urpAssetOriginalValid = TryReadUrpAssetScale(currentAsset, out _urpAssetOriginalScale);
                if (!_urpAssetOriginalValid)
                {
                    return;
                }
            }

            float desired = Mathf.Clamp(renderScale, 0.25f, 1f);
            if (TryReadUrpAssetScale(_urpAsset, out float currentScale) && !NearlyEqual(currentScale, desired))
            {
                TryWriteUrpAssetScale(_urpAsset, desired);
            }
        }

        private void RestoreUrpAssetInternal()
        {
            if (_urpAsset != null && _urpAssetOriginalValid)
            {
                if (TryReadUrpAssetScale(_urpAsset, out float currentScale) &&
                    !NearlyEqual(currentScale, _urpAssetOriginalScale))
                {
                    TryWriteUrpAssetScale(_urpAsset, _urpAssetOriginalScale);
                }
            }

            _urpAssetOriginalValid = false;
        }

        private void RestoreUrpAssetRenderScale()
        {
            try
            {
                RestoreUrpAssetInternal();
            }
            finally
            {
                _urpAsset = null;
                _urpAssetOriginalValid = false;
            }
        }
    }
}
