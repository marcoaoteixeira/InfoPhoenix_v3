# InfoPhoenix – POC: app de bandeja + Blazor Server num único .exe

Um processo WinForms sem janela (só `NotifyIcon`) hospeda, no mesmo processo, um Blazor Web App
(interatividade Server) via Kestrel em `127.0.0.1:<porta livre>` e abre o navegador padrão.

## Estrutura

```
poc/
├─ InfoPhoenix.Poc.slnx
├─ src/InfoPhoenix.Poc/
│  ├─ Program.cs                      // Main [STAThread]: mutex de instância única, Serilog, Application.Run
│  ├─ Tray/TrayApplicationContext.cs  // NotifyIcon + menu
│  ├─ Web/WebAppFactory.cs            // monta o WebApplication (Kestrel só em loopback)
│  ├─ Web/WebHostManager.cs           // Start / Stop / Restart (StopAsync + DisposeAsync + novo app)
│  ├─ LoggingSetup.cs, AppInfo.cs
│  ├─ Components/                     // App.razor, Routes, Layout, Pages (Home, Counter)
│  ├─ wwwroot/                        // app.css, favicon.svg
│  └─ build/SingleFileStaticAssets.targets   // ver "Por que o target MSBuild"
└─ tests/InfoPhoenix.Poc.Tests/       // sobe o host de verdade e testa reinício/parada
```

## Menu da bandeja

| Item | Ação |
|---|---|
| **Abrir Aplicativo** (ou duplo clique no ícone) | abre a URL atual no navegador padrão |
| ─ | |
| Procurar Atualizações | sem ação (só registra no log) |
| ─ | |
| Criar Backup de Dados | sem ação (só registra no log) |
| Visualizar Logs | abre o arquivo de log mais recente com o app padrão para `.log` |
| Reiniciar Aplicação | `StopAsync` → `DisposeAsync` → cria outro `WebApplication` **na mesma porta** (as abas abertas reconectam) |
| ─ | |
| Fechar | para o host e encerra o processo |

Ícone provisório: `Assets/app.ico` (círculo laranja com "IP", 16–256 px). É o ícone do .exe e vai embutido
como recurso para a bandeja.

Logs: `%LOCALAPPDATA%\InfoPhoenix\logs\infophoenix-AAAAMMDD.log` (rolagem diária, 10 MB, 14 arquivos).
O `Log.Logger` é estático e o host usa `AddSerilog()` sem descartá-lo, então sobrevive aos reinícios.

Argumento opcional: `--no-browser` (não abre o navegador ao iniciar; útil para autostart/testes).

## Comandos

```powershell
# desenvolvimento
dotnet run --project src/InfoPhoenix.Poc

# testes (sobe Kestrel real em 127.0.0.1)
dotnet test

# publicação: gera SOMENTE artifacts/publish/InfoPhoenix.Poc.exe (~64 MB, self-contained win-x64)
dotnet publish src/InfoPhoenix.Poc -c Release -o artifacts/publish
```

## Por que o target MSBuild (`build/SingleFileStaticAssets.targets`)

Dois problemas encontrados no .NET 10 (SDK 11.0.101 compilando `net10.0-windows`):

1. **`blazor.web.js` some em app `WinExe`.** O script vem do pacote
   `Microsoft.AspNetCore.App.Internal.Assets`, cujo target `_AddBlazorFrameworkStaticWebAssets` tem
   `Condition="'$(OutputType)' == 'Exe'"`. Com `WinExe` (necessário para não abrir console), a página
   renderiza mas fica sem interatividade (404 em `/_framework/blazor.web.js`).
   O target `IpAddBlazorFrameworkStaticWebAssetsForWinExe` repete o mesmo registro para `WinExe`.
2. **`PublishSingleFile` deixa `wwwroot\` e `*.staticwebassets.endpoints.json` fora do bundle.**
   O bundle é gerado em `ComputeFilesToPublish` e os static web assets só são copiados *depois*
   (`CopyStaticWebAssetsToPublishDirectory`), soltos ao lado do .exe. Sem o manifesto,
   `MapStaticAssets()` lança `InvalidOperationException` no start.
   O target `IpIncludeStaticWebAssetsInBundle` roda antes de `_ComputeFilesToBundle`, calcula os assets
   de publish com as mesmas tasks do SDK e os injeta (mais o manifesto) em `ResolvedFileToPublish`.
   Os outros dois targets evitam/apagam a cópia solta.

Com `IncludeAllContentForSelfExtract=true` o conteúdo é extraído na 1ª execução para
`%TEMP%\.net\InfoPhoenix.Poc\<hash>\` (configurável por `DOTNET_BUNDLE_EXTRACT_BASE_DIR`) e
`AppContext.BaseDirectory` aponta para lá; por isso `ContentRootPath = AppContext.BaseDirectory`.
O SDK avisa (NETSDK1244) que esse modo é "legado"; o aviso está suprimido de propósito.

Fora de questão: **Native AOT e trimming** não são suportados por Blazor Server.

## Validado

- `dotnet publish` gera só o `.exe` (64,2 MB).
- Exe rodando: HTML, `app.css`, `InfoPhoenix.Poc.styles.css` (CSS isolado), `favicon.svg` e
  `_framework/blazor.web.js` (fingerprinted) → 200; `POST /_blazor/negotiate` → 200; Kestrel escuta só
  em `127.0.0.1`.
- Navegador: contador interativo funciona (3 cliques → "Valor atual: 3"), sem erros no console.
- Testes: reinício mantém a porta e recria a instância (4 reinícios seguidos), parada libera a porta.
- Não testado automaticamente: os cliques no menu da bandeja em si (fazer à mão).

## Pontos em aberto

- 1ª execução de uma versão nova extrai ~400 arquivos (~5 s); as seguintes reaproveitam a pasta.
  Versões antigas ficam em `%TEMP%\.net\InfoPhoenix.Poc\` (limpeza fica para o updater).
- Ícone é provisório: trocar `Assets/app.ico` pelo definitivo.
- Escuta só em `127.0.0.1` e sem autenticação: qualquer processo local do usuário acessa a porta.
