# Flowchart (OSM)

Gera o fluxograma dos fluxos do COM a partir dos cartridges do OSM (`.par`):

**Fulfillment mode → fulfillment pattern → functions na ordem de execução → fluxos de cada function**

Tudo roda no seu computador. Nenhum dado do cartridge é enviado para fora.

## Instalar (uma vez)

1. Extraia este zip numa pasta qualquer, por exemplo em Downloads.
2. Dê dois cliques em **`Instalar.bat`**.
   - Se aparecer "O Windows protegeu o computador" ou "Aviso de segurança", clique em **Mais informações → Executar assim mesmo** ou em **Executar**.
   - Se essas opções não aparecerem, antes de extrair clique com o botão direito no **zip → Propriedades**, marque **Desbloquear**, clique em **OK** e extraia de novo.
3. O instalador compila o app na sua máquina com o compilador que já vem no Windows. Não precisa de .NET SDK nem de Visual Studio. Ele instala o app em `%LOCALAPPDATA%\Programs\Flowchart` e cria os atalhos **Flowchart** na área de trabalho e no menu Iniciar.

### Ícone

O exe, os atalhos e a janela usam o logo do Flowchart (`codigo/recursos/icone.ico`). O cabeçalho da janela usa o mesmo logo, em `codigo/recursos/marca.png`. Para trocar, substitua esses dois arquivos e rode o `Instalar.bat` de novo.

Para **atualizar**, extraia o pacote novo e rode o `Instalar.bat` de novo. Se você ajustou o `regras.json`, ele é mantido. A versão nova das regras fica ao lado, como `regras.padrao.json`.

Para **remover**, use o `Desinstalar.bat`, que fica na pasta deste pacote e também na pasta de instalação.

## Usar

A janela segue três etapas:

1. **Cartridges (.par):** clique em **+ Adicionar .par** e escolha os cartridges do COM, por exemplo o `OI_OSM_COM_FIBRA.par`. A versão de cada um aparece entre colchetes. Se a orquestração estiver em outro cartridge, adicione os dois.
2. **Escolha os fluxos:** clique em **Ler fluxos dos .par**. A árvore mostra os **fulfillment modes** e, dentro de cada um, os **patterns**.
   - Marcar um modo marca todos os patterns dele.
   - Use **Buscar** para filtrar a lista.
   - Para tirar as caixas cinza das dependências de outros patterns, desmarque **Mostrar dependências de outros patterns**.
   - Opcional: **Comparar com o .par anterior** e **Histórico do repositório (Git/SVN)**, explicados em "O que mudou" mais abaixo.
3. **Gerar:** clique em **Gerar página HTML…** ou em **Gerar draw.io…**. O app pergunta **onde salvar o arquivo** e já sugere um nome com o fluxo e a versão do cartucho.
   - A página HTML abre sozinha no final.
   - Os botões **Abrir arquivo** e **Abrir pasta** levam ao último arquivo gerado.

### O que sai

| Arquivo | Para quê |
|---|---|
| `.html` | Página interativa. Abre no Edge ou no Chrome e pode ser compartilhada. Tem busca, zoom, detalhes ao clicar e clique duplo para abrir um fluxo. |
| `.drawio` | Editável no draw.io (app ou diagrams.net). Para Visio: **Arquivo → Exportar como → VSDX**. |

### Na página HTML

- **Visão geral:** um cartão por fulfillment mode com os patterns dentro.
- **Fluxo de um pedido:**
  - Escolha o fulfillment mode e marque os produtos do pedido.
  - O app junta as functions de todos, aplica as dependências entre eles e mostra a ordem de execução, como um orchestration plan.
  - Functions com o mesmo nome em produtos diferentes aparecem numa caixa só, com uma etiqueta colorida para cada produto. É um order component só, então ele espera tudo de que depende, em qualquer produto.
  - Cada seta tem a cor do produto cujo orchestration plan define a dependência (e o nome dele, quando a seta passa por cima das outras).
  - Dependências que as etapas anteriores já garantem ficam ocultas; marque **Mostrar dependências já cobertas** para vê-las tracejadas. Clicando na function, o painel lista tudo o que ela aguarda e de qual produto vem cada regra.
- **Cada mode + pattern:**
  - As functions vêm numeradas pela ordem de execução. Mesmo número = rodam em paralelo.
  - Dentro de cada function aparecem os fluxos no formato `NomeDoProcess - o que ele é`.
  - Quando uma function espera functions de **outro pattern**, aparece antes dela uma caixa cinza com a lista. Para escondê-la, desmarque **Mostrar as dependências de outros patterns** antes de gerar.
- **Página de cada process** (marque **Incluir a página de cada process** antes de gerar):
  - As tasks aparecem ligadas na ordem do process. Cada seta mostra o status da transição (`success`, `technical_error`, `true`/`false`...). As voltas/retrabalho ficam tracejadas.
  - Os subprocessos aparecem em verde com o selo ↗: clique duplo (ou o botão **Abrir** no painel) abre a página do subprocess. A página dele já vai junto no arquivo gerado.
  - As tasks de automação mostram as filas JMS que usam: `→` fila para onde envia e `←` fila de onde recebe a resposta. O nome real vem das propriedades do cartridge; a variável `%{...}` aparece no painel de detalhes, junto com a fila de resposta padrão do OSM.

### O que mudou (comparação de versões e histórico)

O .par não guarda histórico (todos os arquivos têm a data do build). Há duas formas de ver o que mexeu; as duas aparecem só na página HTML.

- **Comparar com o .par anterior:** escolha o .par da versão anterior (ex.: v1.2.74) e gere a página com o atual (ex.: v1.2.81).
  - A página ganha a aba **Alterações**: processes alterados, novos e removidos, mudanças na orquestração (functions e dependências de cada pattern/mode) e outros arquivos alterados, com filtro.
  - Em cada process: tasks novas/removidas, ligações novas/removidas (com o status), filas que mudaram e o diff da definição da task, da automação (automationMap) e da XQuery (do `resources.zip`).
  - Nos desenhos, o que mudou fica com contorno e selo **ALTERADO** (laranja) ou **NOVO** (verde) — inclusive os fluxos dentro das functions que levam a um process alterado. Clicando na task, o painel mostra o que mudou nela e o diff.
  - A versão do cartridge escrita dentro dos XML (ex.: `<cartridgeVersion>` de cada automação) é ignorada, para não acusar tudo como alterado.
- **Histórico do repositório (Git/SVN):** escolha a pasta do projeto do Design Studio que está no Git ou no SVN. Precisa de **Incluir a página de cada process** marcado e do `git` (ou `svn`) instalado.
  - No painel de cada process aparece a **última alteração** (data e autor) e os 5 últimos commits que mexeram nos arquivos dele (process, tasks e XQuery), com a mensagem e o diff dos 3 mais recentes.
  - Os arquivos são achados pelo nome (o do process, o das tasks e o das XQuery). Nada é enviado para fora: o app só roda `git log`/`git show` (ou `svn log`/`svn diff`) na sua máquina.

## Se algo não aparecer certo

O app reconhece os elementos do XML pelo `regras.json`, que fica na pasta de instalação.

1. No app, clique em **Inspecionar estrutura…**. Na pergunta sobre exemplos de valores, responda **Não**, para o relatório levar só os nomes dos elementos, sem dados do cliente. Depois, escolha onde salvar o arquivo.
2. Envie o `estrutura do cartridge.txt` para quem mantém o app.

Depois de ajustar o `regras.json`, basta ler os fluxos de novo. Não precisa reinstalar.

## Para quem for mexer no código

O código fica em `codigo/src`, em C# 5 / WinForms / .NET Framework 4.8. O `Instalar.bat` é também o script de build: altere o código e rode o `.bat` de novo.

| Arquivo | O que faz |
|---|---|
| `Leitura.cs` | Abre os `.par` (zip, inclusive os aninhados) e lê os XML |
| `Extrator.cs` | Reconhece fulfillment modes, patterns (`productSpec`), functions (`orderComponentSpec` → `executedByTask`), dependências (`transition`), processes (tasks ligadas por `transition/from/activity`) e as filas JMS das automações (`automationMap.xml`) |
| `Layout.cs` | Posiciona functions em colunas pela ordem, os fluxos dentro de cada uma e o quadro da Visão geral |
| `Svg.cs`, `Drawio.cs`, `Html.cs` | Desenho, arquivo draw.io e página HTML |
| `Janela.cs` | Janela do app |
| `recursos/pagina.html` | Modelo da página. Inclui a aba "Fluxo de um pedido", que é montada no navegador |
| `recursos/regras.json` | Nomes de elementos XML que o app procura |
| `ferramentas/GerarIcone.cs` | Converte o `logo.png` em `.ico` durante a instalação |

Versão 3.8

© 2026 Luanna Oliveira. Todos os direitos reservados. Versão, data de criação e copyright também aparecem em **Sobre**, no app (F1).
