# Faxina

[English](README.md) | **Português (BR)**

[![ci](https://github.com/Raisedpedro/Faxina/actions/workflows/ci.yml/badge.svg)](https://github.com/Raisedpedro/Faxina/actions/workflows/ci.yml)

**Limpeza segura e baseada em regras para Windows — com núcleo portátil.**

A Faxina encontra caches, sobras de instaladores e pastas de dados órfãs, mostra as
evidências e só apaga o que você aprovar. Toda exclusão vai para a **Lixeira**; não existe
caminho de exclusão permanente no código.

> Status: MVP inicial (`0.5.0`). O formato de regras e a CLI já são utilizáveis, mas
> espere mudanças antes do `1.0`.

---

## Por que outra ferramenta de limpeza?

A maioria dos "limpadores" é opaca ("liberamos 12 GB!") ou perigosa (mexer no registro,
exclusão recursiva, pastas de anti-cheat). A Faxina é construída sobre regras rígidas:

1. **Somente leitura por padrão.** `scan` e `orphans` nunca escrevem no disco.
2. **Dry-run por padrão.** `clean` mostra o que *faria* a menos que você passe `--apply`.
3. **Somente Lixeira.** Toda exclusão usa a lixeira do sistema (`SHFileOperation` com
   `FOF_ALLOWUNDO`). Não existe função de exclusão permanente.
4. **Evidência, não chute.** Cada candidato mostra se o app está instalado e se um
   processo relacionado está rodando.
5. **Regras declarativas.** Os caminhos ficam em pacotes JSON, não no código, para serem
   revisáveis e testáveis.
6. **Guarda de segurança rígida.** Pastas de sistema, documentos do usuário, raízes de
   disco e symlinks/junctions são bloqueados antes mesmo de medir o tamanho.

A Faxina **não** apaga `WinSxS`, `DriverStore`, chaves de registro ou componentes do
Windows. Para esses casos existem módulos dedicados, **somente relatório**.

## Recursos

- `scan` — transforma pacotes de regras em candidatos concretos e medidos (somente leitura).
- `orphans` — relatório heurístico das pastas de topo em `%LOCALAPPDATA%`, `%APPDATA%` e
  `%PROGRAMDATA%` sem app instalado (registro + MSIX/Store) ou processo correspondente.
- `clean` — plano em dry-run ou remoção para a Lixeira com resultado por item.
- `drivers` — inventário de drivers somente leitura com detecção de duplicados antigos (pnputil).
- `winsxs` — relatório do component store (DISM; requer administrador).
- `history` — manifestos de auditoria de cada limpeza aplicada.
- `restore` — restauração guiada: lista os itens e abre a Lixeira.
- `rules` — lista o pacote de regras carregado.
- `doctor` — ambiente, elevação, apps/processos indexados e saúde das regras.
- Interface desktop em Avalonia (`Faxina.Gui`) com o mesmo fluxo scan/clean/órfãos/histórico.
- Saída JSON estável (`--json`) para automação e futuras GUIs.
- 47 regras conservadoras de fábrica (caches de instalador, navegador/GPU, dev, logs de
  launchers e dados órfãos).

## Interface gráfica

![Faxina GUI](docs/gui.png)

O app Avalonia reutiliza o mesmo motor, pacotes de regras e guarda de segurança da CLI:

- **Auto-seleção:** itens seguros recomendados já vêm marcados após o scan.
- **Shaders de GPU são opcionais:** caches D3D/NVIDIA ficam desmarcados e mostram um aviso
  de que limpar força os jogos a recompilar shaders (primeira execução mais lenta).
- **Explicações:** cada linha mostra categoria, tamanho, evidência (app instalado / processo
  em uso) e a descrição da regra; ao selecionar, aparece o detalhe completo.
- **Ações em lote:** marcar recomendados, desmarcar tudo, abrir pasta.
- **Órfãos** é somente leitura; **Histórico** lista manifestos e abre a Lixeira.

```powershell
dotnet run --project src/Faxina.Gui -c Release
```

Se a GUI fechar sozinha, veja `%LOCALAPPDATA%\Faxina\logs\gui.log` (botão **Abrir log** na
aba Histórico).

## Requisitos

- Windows 10/11 (x64, build 19041+)
- [.NET 10 SDK](https://dotnet.microsoft.com/) para compilar; o binário publicado
  framework-dependent precisa do runtime .NET 10.

## Compilar

```powershell
git clone https://github.com/Raisedpedro/Faxina.git
cd Faxina
dotnet build -c Release
dotnet test -c Release
```

Rodar a partir do código:

```powershell
dotnet run --project src/SweepKit.Cli -c Release -- doctor
```

Publicar um executável único, framework-dependent:

```powershell
dotnet publish src/SweepKit.Cli -c Release -r win-x64 --self-contained false -o publish
.\publish\faxina.exe doctor
```

## Uso

```text
faxina scan    [--rules DIR] [--risk safe|caution|dangerous] [--only TEXT] [--json FILE]
faxina orphans [--root PATH] [--min-confidence low|medium|high] [--top N] [--json FILE]
faxina clean   [--rules DIR] [--risk LEVEL] [--only TEXT] [--apply] [--yes] [--json FILE]
faxina drivers [--all] [--provider TEXT] [--json FILE]
faxina winsxs  [--json FILE]              (requer administrador)
faxina history [--limit N] [--json FILE]
faxina restore [ID] [--open]
faxina rules   [--rules DIR]
faxina doctor  [--rules DIR]
```

### Scan

```powershell
faxina scan
faxina scan --risk safe --json report.json
faxina scan --only "Dev cache"
```

`--risk` define o **risco máximo** incluído. `scan` mostra tudo por padrão.

### Órfãos (somente relatório)

```powershell
faxina orphans --min-confidence high --top 30
```

O detector normaliza os nomes das pastas e compara com apps instalados (registro clássico
**e** MSIX/Store) e nomes de processos em execução. É um **gerador de pistas**, não prova:
ferramentas portáteis, saves de jogos e seus próprios projetos podem aparecer. O comando
nunca apaga nada.

### Limpeza

```powershell
faxina clean                      # dry run, apenas regras safe
faxina clean --risk caution       # inclui regras caution no plano
faxina clean --apply              # pede confirmação e manda para a Lixeira
faxina clean --apply --yes        # não interativo (CI / scripts)
faxina clean --only "Installer cache" --apply
```

Itens são pulados automaticamente quando:

- um processo relacionado está rodando;
- a regra exige elevação e o processo não está elevado;
- a guarda de segurança rejeita o caminho.

### Drivers (somente relatório)

```powershell
faxina drivers
faxina drivers --all --provider NVIDIA
faxina drivers --json drivers.json
```

Lê `pnputil /enum-drivers`, mede cada pacote em `DriverStore\FileRepository` (melhor
esforço) e agrupa **duplicados substituídos** por INF original + fornecedor. O parser
funciona com saída em português e inglês porque não depende dos rótulos dos campos.

A Faxina nunca remove drivers. Se você decidir remover um, use um terminal elevado:

```powershell
pnputil /delete-driver oemXX.inf /uninstall
```

### WinSxS (somente relatório, admin)

```powershell
faxina winsxs
faxina winsxs --json winsxs.json
```

Executa `DISM /Online /Cleanup-Image /AnalyzeComponentStore /English` e interpreta os
tamanhos, a quantidade de pacotes recuperáveis e a recomendação oficial. Ele **nunca**
chama `/StartComponentCleanup` nem `/ResetBase`.

### Histórico e restauração guiada

Cada `clean --apply` grava um **manifesto de auditoria** em
`%LOCALAPPDATA%\Faxina\history`, listando o que foi para a Lixeira, tamanho, regra e
horário.

```powershell
faxina history
faxina restore latest
faxina restore clean-20261201-120000 --open
```

`restore` mostra os itens do manifesto e, com `--open`, abre a Lixeira para você escolher
**Restaurar**. A restauração automática via Shell **não** é feita: os verbos da Lixeira são
localizados e modais e podem travar a CLI (nós testamos).

### JSON

Todo comando aceita `--json <arquivo>` e grava um documento estável e versionado
(`kind: scan | clean | orphans | drivers | winsxs | history`).

## Pacotes de regras

As regras são JSON simples em `rules/windows/*.json`:

```json
{
  "version": 1,
  "rules": [
    {
      "id": "squirrel-machine-installs",
      "title": "Squirrel installer cache",
      "category": "Installer cache",
      "risk": "safe",
      "description": "Cached setup packages. Deleting does not uninstall the app.",
      "paths": ["%PROGRAMDATA%\\SquirrelMachineInstalls"],
      "detect": {
        "processes": ["Discord"],
        "installedAppPatterns": ["Discord"]
      }
    }
  ]
}
```

Os caminhos aceitam variáveis `%WINDOWS%` / `$UNIX` e curingas `*` / `?`.
Veja [docs/RULES.md](docs/RULES.md) para o schema completo (em inglês).

## Modelo de segurança

| Guarda | Comportamento |
|---|---|
| Raízes protegidas | `%WINDIR%`, `WindowsApps`, `ProgramData\Microsoft`, `Package Cache`, `SoftwareDistribution`, Documentos/Desktop/Downloads etc. do usuário |
| Raízes permitidas | `%LOCALAPPDATA%`, `%APPDATA%`, `%PROGRAMDATA%`, `%PROGRAMFILES%`, `%TEMP%` |
| Raízes de disco | recusadas |
| Symlinks / junctions | recusados (nunca seguidos) |
| Processos em execução | candidato pulado |
| Elevação | regras que exigem admin são puladas quando não elevado |
| Exclusão | Lixeira via `SHFileOperation` + `FOF_ALLOWUNDO` |
| Auditoria | cada limpeza aplicada grava um manifesto JSON em `%LOCALAPPDATA%\Faxina\history` |

A guarda roda **antes** de medir o tamanho, então uma regra ruim não consegue nem
percorrer uma árvore protegida.

## Roadmap

- [x] Módulo `drivers` somente relatório (`pnputil /enum-drivers`, duplicados/órfãos)
- [x] Módulo `winsxs` somente relatório (`DISM /AnalyzeComponentStore`)
- [x] Probe de apps MSIX / Microsoft Store
- [ ] Lixeira e probes de pacotes para Linux e macOS (o núcleo já é portátil)
- [x] Manifesto de restauração/undo (guiado: auditoria + Lixeira)
- [ ] GUI (Avalonia) em cima do contrato JSON
- [ ] Empacotamento `winget` / Scoop e releases assinados

## Contribuindo

Issues e PRs são bem-vindos. Leia [CONTRIBUTING.md](CONTRIBUTING.md) e
[SECURITY.md](SECURITY.md) antes. Novas regras precisam de justificativa e, quando
possível, um teste.

## Licença

MIT — veja [LICENSE](LICENSE).

---

## Aviso

Ferramenta de limpeza mexe em arquivos. O padrão é **somente leitura / dry-run**, e toda
exclusão vai para a **Lixeira**. Sempre revise a saída de `scan` e `orphans` antes de usar
`--apply`. Pastas de jogos, projetos pessoais e ferramentas portáteis podem aparecer como
"órfãs" — o detector é heurístico. Mantenha backup dos seus dados.
