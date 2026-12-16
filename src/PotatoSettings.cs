namespace RepoPotatoMode
{
    /// <summary>
    /// Copia imutavel dos valores atuais do RepoPotatoMode.cfg usada em cada reaplicacao.
    /// </summary>
    internal sealed class PotatoSettings
    {
        public int TextureMipmapLimit = 5;
        public float LodBias = 0.05f;
        public bool DisableShadows = true;
        public bool DisablePostProcessing = true;
        public bool DisableParticlesAndFog = true;
        public float RenderScale = 0.25f;
        public bool ReplaceHeavyShaders = true;
        public bool DisableDynamicLights = true;
        public bool ForceLowWindowRes = true;
        public int TargetWidth = 640;
        public int TargetHeight = 360;
        public bool FullscreenStretch = true;
    }
}
