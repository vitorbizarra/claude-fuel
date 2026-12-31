<div align="center">

<img src="docs/images/clawd-gas-pump.png" width="260" alt="Clawd abastecendo numa bomba de combustível">

# ClaudeFuel

**Os limites de uso do Claude (5 horas e semanal), direto na barra de tarefas do Windows.**

[![Última release](https://img.shields.io/github/v/release/vitorbizarra/claude-fuel?label=release)](https://github.com/vitorbizarra/claude-fuel/releases/latest)
![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)

[English](README.md) · **Português**

<br>

<img src="docs/images/taskbar.png" width="460" alt="ClaudeFuel na barra de tarefas: 42% da sessão de 5 horas, 78% do semanal e 93% do semanal Opus, com o tempo até reiniciar">

<br><br>

[**Baixar para Windows**](https://github.com/vitorbizarra/claude-fuel/releases/latest/download/ClaudeFuel-win-Setup.exe)

</div>

---

## Recursos

<table>
<tr>
<td width="50%" valign="top">

**Na barra de tarefas**

- Porcentagem de cada limite escolhido, com um medidor vertical que muda de cor
  perto do fim (laranja a partir de 75%, vermelho a partir de 90%)
- Legenda curta (`5h`, `7d`) e, se quiser, o tempo até reiniciar (`5h · 2h13`)

**No painel** (clique no widget)

- Sessão atual (5 horas), semanal e, quando o plano tiver, semanal por modelo (Opus, Sonnet)
- Quanto já foi usado, quando cada limite reinicia ("Reinicia em 2 h 13 min · hoje às 18:40")
- Uso extra, se estiver ligado na conta, e o plano (Pro, Max...)
- Botão para atualizar na hora

</td>
<td width="50%" align="center">
<img src="docs/images/popup-pt.png" alt="Painel do ClaudeFuel com os limites de 5 horas, semanal e semanal Opus" width="340">
</td>
</tr>
<tr>
<td width="50%" align="center">
<img src="docs/images/config-pt.png" alt="Configurações do ClaudeFuel" width="300">
</td>
<td width="50%" valign="top">

**Configurações** (engrenagem no painel)

- Quais limites aparecem na barra
- Medidor, nome do limite e tempo até reiniciar no widget
- Porcentagem usada ou restante (o "combustível")
- Atualizar a cada 1, 2, 5 ou 10 minutos
- Idioma: português, inglês ou o mesmo do Windows
- Posição: ao lado da bandeja do sistema ou à esquerda
- Tema do painel e cor de destaque
- Iniciar com o Windows e atualizações automáticas

</td>
</tr>
</table>

## Instalar

1. Tenha o [Claude Code](https://claude.com/claude-code) (`claude` no terminal) ou o Claude
   Desktop com a sua conta do Claude. O Claude Code fornece os números mais completos.
2. Baixe o [`ClaudeFuel-win-Setup.exe`](https://github.com/vitorbizarra/claude-fuel/releases/latest/download/ClaudeFuel-win-Setup.exe) e execute.
3. O Windows SmartScreen pode avisar *"O Windows protegeu o computador"*, porque o
   instalador não é assinado. Clique em **Mais informações → Executar assim mesmo**.

A instalação é por usuário, em `%LocalAppData%\ClaudeFuel`, sem pedir administrador, e
o ClaudeFuel passa a iniciar com o Windows. Atualizações são baixadas em segundo plano
e aplicadas na próxima vez que ele abrir, ou na hora pelo menu de botão direito do widget.

Para desinstalar: **Configurações → Aplicativos → ClaudeFuel**.

### De onde vêm os números

O ClaudeFuel lê o login do Claude Code em `%USERPROFILE%\.claude\.credentials.json`
(ou em `%CLAUDE_CONFIG_DIR%`) e consulta `https://api.anthropic.com/api/oauth/usage`,
o mesmo endpoint que o comando `/usage` do Claude Code usa. O token só é enviado para a
Anthropic e nunca é gravado em outro lugar nem no log.

O ClaudeFuel **não renova** o login: quem faz isso é o Claude Code. Sem um login válido, o
ClaudeFuel mostra a última leitura que o Claude Desktop gravou em
`%APPDATA%\Claude\plan-usage-history.json`, sem mexer no login do Desktop. Nesse modo:

- O Claude Desktop precisa estar aberto; ele grava uma leitura a cada 15 minutos, mais ou
  menos, e leituras com mais de 30 minutos são ignoradas.
- Só aparecem os limites de 5 horas e semanal, sem limites por modelo nem uso extra.
- O horário de reinício só aparece se o login do Claude Code já o informou desde que o ClaudeFuel abriu.

### Problemas comuns

- **"Nenhum uso encontrado":** abra o Claude Desktop e espere um pouco, ou rode `claude` e faça login com a conta do Claude
  (login por chave de API não tem limites de 5 horas/semanal).
- **O widget não aparece direito na barra:** ligue **Desenhar por cima da barra** nas configurações.
- **Log:** `%LOCALAPPDATA%\ClaudeFuel\claudefuel.log`

## Limitações conhecidas

- O endpoint de uso **não é uma API pública documentada** e pode mudar sem aviso.
  O mesmo vale para o arquivo do Claude Desktop.
- O encaixe na barra **não é uma API oficial** e pode quebrar com atualizações do Windows.
- Barra de tarefas vertical (Windows 10) ainda não é suportada: o widget fica oculto.
- No Windows 11, a posição à esquerda pode cobrir o botão de Widgets do Windows.

## Desenvolvimento

Requer Windows 10 1809+ ou Windows 11 (x64) e o [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/ClaudeFuel              # dentro da barra
dotnet run --project src/ClaudeFuel -- --overlay # por cima da barra
dotnet run --project src/ClaudeFuel -- --demo    # números fictícios, sem rede (roda ao lado do app normal)
```

### Como funciona

| Parte | Arquivo | API |
|---|---|---|
| Encaixe na barra | `Taskbar/TaskbarHost.cs` | Win32 `SetParent` em `Shell_TrayWnd` |
| Uso | `Services/UsageService.cs` | `GET /api/oauth/usage` com o login do Claude Code |
| Reserva do Claude Desktop | `Services/DesktopUsage.cs` | `Claude/plan-usage-history.json` (só leitura) |
| Credenciais | `Services/ClaudeCredentials.cs` | `.claude/.credentials.json` (só leitura) |
| Interface | `Views/` | WPF |

No **Windows 10** a lista de apps da barra (`MSTaskSwWClass`) é encolhida para abrir
espaço e devolvida ao sair. No **Windows 11** os ícones não podem ser empurrados,
então o widget ocupa o espaço livre ao lado da bandeja.

Outros widgets WPF dentro da barra (como o [TinyDeck](https://github.com/vitorbizarra/tiny-deck))
são respeitados: o ClaudeFuel se coloca à esquerda deles. Widgets que marcam a janela com a
propriedade `TaskbarWidget.Coop` seguem a mesma regra: quem abriu primeiro fica mais
perto da bandeja.

### Gitflow e releases

O repositório usa gitflow (`main`, `develop`, `feature/*`, `release/*`, `hotfix/*`).

- **`build.yml`** compila em `develop`, nas branches do gitflow e em pull requests. Em
  `release/*` e `hotfix/*` também confere se o `<Version>` do `.csproj` é novo.
- **`release.yml`** roda a cada push na `main`. Lê o `<Version>` de
  `src/ClaudeFuel/ClaudeFuel.csproj`; se a release `v<versão>` ainda não existe, compila o
  app self-contained, empacota com o [Velopack](https://velopack.io), cria a tag e publica
  a release **já publicada** (nunca como rascunho), com instalador, versão portátil,
  pacotes de atualização e notas geradas a partir dos commits.

Para lançar uma versão:

```powershell
git flow release start 0.2.0
# suba o <Version> em src/ClaudeFuel/ClaudeFuel.csproj para 0.2.0 e faça o commit
git flow release finish 0.2.0
git push origin main develop --follow-tags
```

Hotfix é igual, com `git flow hotfix start/finish`. O prefixo de tag do git flow deve
ser `v` (`git config gitflow.prefix.versiontag v`), para a tag do finish ser a mesma
que o workflow espera.

A versão do pacote `Velopack` no `.csproj` e a do `vpk` no workflow devem ser iguais.
