# InfoPhoenix :bird:

Esse é o repositório de código do InfoPhoenix, uma nova implementação do antigo
[InfoFenix](https://github.com/marcoaoteixeira/InfoFenix).

## Release Atual :floppy_disk:

* [Releases](https://github.com/marcoaoteixeira/InfoPhoenix/releases)

O instalador `.msi` não exige permissão de administrador nem o .NET instalado.

## Tecnologia :computer:

A grande diferença dessa nova implementação é o runtime utilizado. Na
implementação anterior utilizamos o .NET Framework 4.5, porém a Microsoft já
deixou de dar suporte para essa versão há algum tempo e pensando na
manutenibilidade da solução, optou-se por migrar esse projeto para o
.NET 11.

Principais tecnologias utilizadas:

* C# (.NET 11, `net11.0`)
* ASP.NET Core e Blazor com MudBlazor (aplicação principal, aberta no navegador)
* WinForms (ícone na área de notificação do Windows)
* SQLite (via EF Core) como banco de dados relacional
* Lucene.NET para busca textual
* PdfPig para leitura de arquivos `.pdf`
* Microsoft Word instalado, para leitura de arquivos `.doc` e `.rtf`
* Serilog para os logs
* Velopack para o instalador
* xUnit para testes

## Contribuições :raising_hand:

* @marcoaoteixeira

## Como Abrir Um Chamado :ledger:

1. Para abrir um novo "chamado", vá na aba "Issues", clique no botão
"New Issue" e preencha o formulário.

2. Não esqueça de adicionar a qual categoria essa "issue" pertence, utilizando
o menu "Labels" à sua direita, basta clicar na engrenagem.

3. Caso seja um possível "bug", forneça algum exemplo de como reproduzir o
comportamento, screenshot e o log do sistema.
