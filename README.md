# Repo Potato Mode

[![Licença: MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-b8f55a?style=flat-square)](LICENSE)
[![Versão: 1.0.0](https://img.shields.io/badge/vers%C3%A3o-1.0.0-b8f55a?style=flat-square)](CHANGELOG.md)
[![BepInEx 5.4.23.6](https://img.shields.io/badge/BepInEx-5.4.23.6-7dd3fc?style=flat-square)](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)

Plugin **client-side** para **R.E.P.O.** (BepInEx 5) que aplica o pacote
**Modo Sobrevivência / HD 2000**: reduz resolução interna e da tela, texturas, LOD,
sombras, pós-processamento, partículas, neblina, luzes dinâmicas, reflexos e troca
shaders pesados por um shader ultra-leve — mantendo **tela cheia esticada de verdade**,
sem barras pretas. Feito para PCs fracos, sem alterar rede, RPCs nem gameplay.

**Site oficial (downloads, guia completo e FAQ):** <https://vinisg61-coder.github.io/RepoPotatoMode/>

## Download

| Plataforma | Arquivo | Tamanho | Observações |
| --- | --- | --- | --- |
| **Windows 10/11** | [`RepoPotatoMode-Setup-1.0.0.exe`](docs/downloads/RepoPotatoMode-Setup-1.0.0.exe) | 2,5 MB | Instalador automático com BepInEx 5.4.23.6 incluído. Instalador roda do Windows 7 SP1 ao 11 (64 bits); o jogo exige Windows 10 64-bit. |
| **Linux / Steam Deck** | [`RepoPotatoMode-Linux-x64-1.0.0.run`](docs/downloads/RepoPotatoMode-Linux-x64-1.0.0.run) | 0,9 MB | Instalador autoextraível para R.E.P.O. via **Proton**. Alternativa: [`RepoPotatoMode-Linux-x64-1.0.0.tar.gz`](docs/downloads/RepoPotatoMode-Linux-x64-1.0.0.tar.gz) (656 KB) com `install.sh`. |
| **Manual / avançado** | [`RepoPotatoMode-1.0.0.dll`](docs/downloads/RepoPotatoMode-1.0.0.dll) | 61,5 KB | Só o plugin, para quem já usa BepInEx 5. |

Todos os arquivos também ficam anexados na
[Release v1.0.0](https://github.com/vinisg61-coder/RepoPotatoMode/releases/tag/v1.0.0).
Checksums SHA-256: [`docs/downloads/SHA256SUMS.txt`](docs/downloads/SHA256SUMS.txt).
O SHA-256 do plugin é `26d71dcf4d15f2ba9cf3e969ab2c4b637c203eecac683c64143de9659cc3ddfe`.

## O que o mod faz

- **Tela cheia esticada real** — renderiza em `TargetWidth × TargetHeight` (padrão
  `640×360`) e estica o buffer para o monitor inteiro, sem barras pretas e sem FSR.
  Tenta `ExclusiveFullScreen` e, se o driver não aceitar o modo em ~0,5 s, cai
  automaticamente para `FullScreenWindow` com o mesmo buffer baixo.
- **Shaders ultra-leves** — troca shaders pesados por `Legacy Shaders/Diffuse` (ou
  equivalente leve disponível no jogo), preservando textura e cor. Sombras,
  pós-processamento, partículas e neblina são desligados com segurança.
- **Feito para PCs fracos** — `RenderScale = 0.25`, `TextureMipmapLimit = 5`,
  `LodBias = 0.05`, sem luzes dinâmicas nem reflexos, câmera com alcance de 35 m e
  ambiente plano. É o pacote **Modo Sobrevivência / HD 2000**, ativo por padrão.
- **Client-side e seguro no multiplayer** — não altera rede, RPCs, física nem a
  lógica do jogo. Cada jogador vê apenas o próprio downgrade.
- **Restaura tudo ao desligar** — materiais originais, sombras, luzes, reflexos,
  ambiente, câmeras, pós-processamento, configurações gráficas e resolução/modo de
  tela ficam em snapshots. Aperte <kbd>F8</kbd> e tudo volta.
- **Atalhos e configuração ao vivo** — <kbd>F8</kbd> liga/desliga, <kbd>F9</kbd>/<kbd>F10</kbd>
  trocam o preset 16:9, <kbd>F11</kbd> alterna tela cheia esticada ↔ janela. O
  `RepoPotatoMode.cfg` é recarregado sozinho a cada 2 segundos.

## Instalação

> Feche o R.E.P.O. antes de instalar. O BepInEx só é adicionado se ainda não existir —
> outros mods e configurações são preservados.

### Windows 10 / 11

1. Baixe [`RepoPotatoMode-Setup-1.0.0.exe`](docs/downloads/RepoPotatoMode-Setup-1.0.0.exe) e execute.
2. Aceite o pedido do Windows (UAC). O instalador procura o R.E.P.O. nas bibliotecas
   do Steam; se precisar, selecione a pasta que contém `REPO.exe` e `REPO_Data`.
3. Abra o jogo pelo Steam. O modo Potato já inicia ativo.

O instalador instala o BepInEx 5.4.23.6 (Windows x64) somente se ainda não existir,
copia `RepoPotatoMode.dll` para `BepInEx\plugins\` e cria um desinstalador em
*Configurações > Aplicativos > Repo Potato Mode*, que remove apenas o plugin e o
`RepoPotatoMode.cfg` (preservando BepInEx e outros mods).

### Linux / Steam Deck (Proton)

O R.E.P.O. não tem versão nativa para Linux — ele roda pelo **Proton**. Por isso o
pacote instala o BepInEx 5 para Windows dentro da pasta compartilhada do jogo e usa
uma opção de inicialização do Steam para carregar o `winhttp.dll`.

```bash
chmod +x RepoPotatoMode-Linux-x64-1.0.0.run
./RepoPotatoMode-Linux-x64-1.0.0.run
```

No Steam Deck, faça isso no modo Desktop. O instalador detecta Steam nativo, Flatpak
e Snap e lê bibliotecas extras do `libraryfolders.vdf`. Se a pasta do jogo não for
encontrada:

```bash
./RepoPotatoMode-Linux-x64-1.0.0.run --game-dir "/caminho/steamapps/common/REPO"
```

Depois, no Steam, clique com o botão direito em **R.E.P.O.** → **Propriedades** →
**Opções de Inicialização** e cole:

```text
WINEDLLOVERRIDES="winhttp=n,b" %command%
```

Inicie pelo Steam. Outros comandos do instalador (também disponíveis no `install.sh`
do `.tar.gz`): `--status` mostra o que está instalado e `--uninstall` remove apenas o
plugin e o `RepoPotatoMode.cfg`.

### Manual

1. Instale o [BepInEx 5.4.23.6 (Windows x64)](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) na pasta do R.E.P.O. (onde fica `REPO.exe`).
2. Copie `RepoPotatoMode-1.0.0.dll` para `BepInEx/plugins/` (renomeie para `RepoPotatoMode.dll`).
3. No Linux/Proton, não esqueça a opção `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

## Atalhos

| Tecla | Ação |
| --- | --- |
| <kbd>F8</kbd> | Liga/desliga o modo Potato em tempo real (restaura tudo ao desligar). |
| <kbd>F9</kbd> | Preset anterior (ciclo circular), já em tela cheia esticada; salva no `.cfg`. |
| <kbd>F10</kbd> | Próximo preset (ciclo circular); salva no `.cfg`. |
| <kbd>F11</kbd> | Alterna Tela Cheia Esticada ↔ Janela em `TargetWidth × TargetHeight`. |

Presets 16:9: `320×180`, `426×240`, `640×360` (padrão), `854×480`.

## Configuração

O arquivo `BepInEx/config/RepoPotatoMode.cfg` é criado no primeiro início e recarregado
automaticamente a cada 2 segundos:

```ini
[General]
EnabledOnStartup = true
ToggleKey = F8

[Graphics]
TextureMipmapLimit = 5
LodBias = 0.05
DisableShadows = true
DisablePostProcessing = true
DisableParticlesAndFog = true
RenderScale = 0.25
ReplaceHeavyShaders = true
DisableDynamicLights = true
ForceLowWindowRes = true
TargetWidth = 640
TargetHeight = 360
FullscreenStretch = true
```

A descrição de cada opção e dicas de ajuste estão no
[site](https://vinisg61-coder.github.io/RepoPotatoMode/#configuracao). Resumo:

- **Menos agressivo:** aumente `RenderScale` (até `1.0`), diminua `TextureMipmapLimit`
  (até `0`) ou use `800×450` em `TargetWidth`/`TargetHeight`.
- **Máximo desempenho:** mantenha `ReplaceHeavyShaders`, `DisableDynamicLights` e
  `ForceLowWindowRes` em `true`.
- **Só reduzir sem esticar:** use `FullscreenStretch = false` (ou <kbd>F11</kbd>) para
  rodar em janela no mesmo tamanho baixo.
- `EnabledOnStartup` só é lido ao abrir o jogo; as demais opções e a tecla de toggle
  recarregam em até 2 s.

## Compatibilidade e segurança

- **Jogo:** R.E.P.O. (Steam, Windows x64); no Linux/Steam Deck via Proton.
- **Mod loader:** BepInEx 5.4.23.6 (incluído nos instaladores; MIT).
- **Windows:** o instalador roda do Windows 7 SP1 ao 11 (64 bits), mas o R.E.P.O. exige
  Windows 10 64-bit conforme a página da Steam.
- **Multiplayer:** 100% client-side, sem alterar rede, RPCs ou gameplay. R.E.P.O. não
  possui anti-cheat conhecido; ainda assim, use mods por sua conta e risco e respeite
  as regras dos servidores/grupos em que joga.
- **Sem arquivos do jogo:** o projeto não inclui nem distribui assets ou código do R.E.P.O.

## Compilar do código-fonte

Requisitos: .NET SDK 8+, Python 3.10+ (para o pacote Linux) e Inno Setup 6.7+
(para o instalador Windows). Para compilar o plugin, tenha o R.E.P.O. instalado
(ou defina `GameDir`/`REPO_GAME_DIR`).

```powershell
# Plugin (gera dist\RepoPotatoMode.dll)
dotnet build -c Release

# Compila o plugin e gera todos os artefatos em docs\downloads
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 -Version 1.0.0 -RepoSlug USUARIO/RepoPotatoMode
```

O `package-release.ps1` baixa e verifica o BepInEx 5.4.23.6 (SHA-256 conferido), compila
o instalador Windows com Inno Setup, gera o `.tar.gz` e o `.run` para Linux/Proton e
grava o `SHA256SUMS.txt`. A publicação é feita pelo site em `docs/` (GitHub Pages) e
pela GitHub Release criada pelo workflow `.github/workflows/release.yml` ao empurrar uma
tag `v*`.

## Estrutura do repositório

- `src/` — código-fonte do plugin (C# / BepInEx 5). `PotatoController.Survival.cs`
  concentra o pacote Modo Sobrevivência/HD 2000, incluindo tela cheia esticada e a
  correção dos visuais do jogador local.
- `RepoPotatoMode.csproj`, `NuGet.config` — projeto e feeds NuGet.
- `installer/` — script Inno Setup (`RepoPotatoMode.iss`) e ícone do instalador.
- `linux/` — `install.sh` (Steam/Proton) e `README-LINUX.md`.
- `scripts/` — `package-release.ps1`, `make-linux-package.py` e `ensure-bepinex.ps1`.
- `docs/` — site estático publicado no GitHub Pages, com os downloads em `docs/downloads/`.
- `third_party/`, `THIRD-PARTY-NOTICES.md` — licenças e avisos de terceiros.
- `.github/workflows/release.yml` — valida checksums e publica os anexos da Release.

## Licença e créditos

- Código do mod e do site: [MIT](LICENSE) © Repo Potato Mode contributors.
- [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx) — MIT
  ([licença](third_party/BepInEx-LICENSE.txt)); inclui HarmonyX, MonoMod, Mono.Cecil e
  UnityDoorstop.
- [Inno Setup 6.7.4](https://jrsoftware.org/isinfo.php) — usado para gerar o instalador.
- **R.E.P.O.** é um jogo da Semiwork. Este projeto **não é afiliado, patrocinado ou
  endossado** pela Semiwork. Veja [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
