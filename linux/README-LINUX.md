# Repo Potato Mode — Linux / Steam Deck (Proton)

O **R.E.P.O. não tem versão nativa para Linux**: ele roda pelo **Proton** (Steam Play).
Por isso este pacote não é um AppImage de aplicativo: ele é um **instalador para terminal**
que coloca o BepInEx 5 (build Windows x64, carregado pelo Proton) e o plugin
`RepoPotatoMode.dll` dentro da pasta do jogo.

## Conteúdo do pacote

- `RepoPotatoMode-Linux-x64-1.0.0.run` — instalador automático em arquivo único (recomendado).
- `RepoPotatoMode-Linux-x64-1.0.0.tar.gz` — pacote manual com `install.sh`, `bepinex/` e o plugin.
- `RepoPotatoMode-1.0.0.dll` — apenas o plugin, para quem já usa BepInEx/gerenciador de mods.

## Instalação rápida (arquivo `.run`)

```bash
chmod +x RepoPotatoMode-Linux-x64-1.0.0.run
./RepoPotatoMode-Linux-x64-1.0.0.run
```

O instalador procura o R.E.P.O. nas bibliotecas do Steam (Steam nativo, Flatpak e Snap).
Se necessário, informe a pasta manualmente:

```bash
./RepoPotatoMode-Linux-x64-1.0.0.run --game-dir "$HOME/.steam/steam/steamapps/common/REPO"
```

No Steam Deck, use o modo Desktop para executar o instalador. A pasta costuma ser
`~/.steam/steam/steamapps/common/REPO` (ou em `/run/media/.../steamapps/common/REPO`).

## Instalação manual (`.tar.gz`)

```bash
tar -xzf RepoPotatoMode-Linux-x64-1.0.0.tar.gz
cd RepoPotatoMode-Linux-x64
./install.sh
```

Opções do `install.sh`:

```text
--game-dir CAMINHO   pasta do R.E.P.O. (onde fica REPO.exe)
--status             mostra o que está instalado
--uninstall          remove apenas o plugin e o RepoPotatoMode.cfg
```

Arquivos já existentes do BepInEx (por exemplo, de outros mods) são preservados.

## PASSO OBRIGATÓRIO no Steam (Proton)

O Proton ignora o `winhttp.dll` local por padrão. Depois de instalar:

1. Abra o Steam e clique com o botão direito em **R.E.P.O.** → **Propriedades**.
2. Em **Opções de Inicialização**, cole:

   ```text
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```

3. Feche as propriedades e inicie o jogo normalmente pelo Steam (com Proton).

Se você já usa outras opções de inicialização (por exemplo `gamemoderun`), mantenha-as
depois de `%command%`.

## Como saber se funcionou

- Entre no jogo: o modo Potato já inicia ativo (F8 liga/desliga).
- Deve existir `BepInEx/LogOutput.log` na pasta do jogo com uma linha mencionando
  `Repo Potato Mode`.
- A configuração fica em `BepInEx/config/RepoPotatoMode.cfg` e é recarregada a cada 2 s.

## Atalhos

| Tecla | Ação |
| --- | --- |
| F8 | Liga/desliga o modo Potato |
| F9 / F10 | Preset anterior / próximo (`320x180`, `426x240`, `640x360`, `854x480`) |
| F11 | Alterna Tela Cheia Esticada ↔ Janela |

## Desinstalar

```bash
./RepoPotatoMode-Linux-x64-1.0.0.run --uninstall
```

Opcionalmente remova a opção `WINEDLLOVERRIDES="winhttp=n,b" %command%` das opções de
inicialização do Steam. O BepInEx base é mantido para não quebrar outros mods.

## Solução de problemas

- **O jogo abre, mas o mod não carrega:** confira se a opção de inicialização do Steam
  está exatamente com `WINEDLLOVERRIDES="winhttp=n,b" %command%` e se `winhttp.dll` está
  ao lado de `REPO.exe`.
- **Tela preta ou jogo não abre:** remova temporariamente o plugin de `BepInEx/plugins/`
  e teste com outro Proton (Proton Experimental ou GE-Proton).
- **Quero voltar aos gráficos normais:** pressione F8 dentro do jogo (restaura tudo) ou
  remova o plugin.
- **R.E.P.O. atualizou e algo quebrou:** desative o plugin e aguarde uma atualização do mod.

Licença: MIT (veja `LICENSE`). BepInEx 5.4.23.6 incluído sob licença MIT
(veja `THIRD-PARTY-NOTICES.md`). Projeto não afiliado à Semiwork.
