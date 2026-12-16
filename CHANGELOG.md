# Changelog

Todas as mudanças importantes do **Repo Potato Mode** são registradas neste arquivo.
O formato segue [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/) e o
versionamento segue [SemVer](https://semver.org/lang/pt-BR/).

## [1.0.0] — 2026-12-16

Primeira versão pública.

### Adicionado

- Plugin **client-side** para R.E.P.O. (BepInEx 5.4.23.6) com o pacote **Modo Sobrevivência / HD 2000** ativo por padrão.
- **Tela cheia esticada real**: renderiza em `TargetWidth × TargetHeight` (padrão `640×360`), tenta `ExclusiveFullScreen` e cai automaticamente para `FullScreenWindow` quando o driver não aceita o modo exclusivo, sempre com `Camera.main.rect = (0, 0, 1, 1)` e sem barras pretas.
- Redução de carga: `RenderScale` (0.25), limite de mipmaps (5), LOD bias (0.05), shaders pesados trocados por `Legacy Shaders/Diffuse` (ou equivalente leve disponível), sombras, pós-processamento, partículas e neblina desligados, luzes dinâmicas/reflexos desativados e câmera com alcance reduzido.
- Atalhos em tempo real: **F8** liga/desliga, **F9/F10** ciclam os presets 16:9 (`320×180`, `426×240`, `640×360`, `854×480`), **F11** alterna tela cheia esticada ↔ janela.
- Configuração em `BepInEx/config/RepoPotatoMode.cfg` com recarga automática a cada 2 segundos.
- Snapshot e restauração de tudo que foi alterado ao desligar o modo ou cada opção individualmente.
- **Instalador Windows** (`.exe`, Inno Setup 6.7.4) com BepInEx 5.4.23.6 incluído, detecção do R.E.P.O. nas bibliotecas do Steam, bloqueio se o jogo estiver aberto e desinstalador que preserva BepInEx/outros mods.
- **Pacote Linux / Steam Deck** (`.run` autoextraível e `.tar.gz` com `install.sh`) para R.E.P.O. via **Proton**: detecta Steam nativo, Flatpak e Snap, bibliotecas extras em `libraryfolders.vdf`, aceita `--game-dir`, `--status` e `--uninstall`.
- **Site de download** estático e sem dependências externas em `docs/` (GitHub Pages), com downloads, checksums SHA-256, guias de instalação, atalhos, configuração e FAQ.
- Workflow de release (`.github/workflows/release.yml`) que valida os checksums e anexa os artefatos de `docs/downloads/` à GitHub Release da tag.
- Documentação de licenças de terceiros (`THIRD-PARTY-NOTICES.md`, `third_party/BepInEx-LICENSE.txt`).

### Corrigido

- **Olhos e cabeça do jogador local aparecendo na primeira pessoa**: o jogo esconde o visual do próprio jogador com `ShadowCastingMode.ShadowsOnly` e a layer `PlayerVisualsLocal`. O mod agora ignora esses renderers, nunca converte `ShadowsOnly` em `Off` e preserva esse estado ao restaurar, evitando que a câmera desenhe os olhos/cabeça sem textura na frente da tela.
- Tela cheia esticada real sem letterbox: o `rect` da câmera é reforçado em `LateUpdate` e `Camera.onPreCull`, e o `GraphicsManager` do jogo é sincronizado para não desfazer a resolução forçada.

### Segurança

- Nenhuma alteração em rede, RPCs, física ou lógica de gameplay: o downgrade é apenas visual e local a cada jogador.

[1.0.0]: https://github.com/vinisg61-coder/RepoPotatoMode/releases/tag/v1.0.0
