using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Spectre.Console;
using ToolManutencao.Commands;

namespace ToolManutencao.Services
{
    public class AutomationService
    {
        // Dicionário com Nome Amigável e ID real do Winget
        private readonly Dictionary<string, string> _programasDisponiveis = new()
        {
            // Navegadores
            { "Google Chrome", "Google.Chrome" },
            { "Mozilla Firefox", "Mozilla.Firefox" },

            // Vídeo Chamada
            { "Zoom", "Zoom.Zoom" },
            { "Microsoft Teams", "Microsoft.Teams" },

            // Vídeos
            { "VLC Media Player", "VideoLAN.VLC" },

            // PDF
            { "Adobe Acrobat Reader DC", "Adobe.Acrobat.Reader.64-bit" },

            // Acesso Remoto
            { "AnyDesk", "AnyDesk.AnyDesk" },
            { "TeamViewer", "TeamViewer.TeamViewer" },

            // Compressão
            { "WinRAR", "RARLab.WinRAR" },

            // Runtime
            { "Java Runtime Environment", "Oracle.JavaRuntimeEnvironment" },

            // Office
            { "Microsoft Office 365", "Microsoft.Office" }
        };

        // Códigos do winget que indicam que o programa já está instalado e atualizado
        private const int WingetSemAtualizacao = unchecked((int)0x8A15002B);
        private const int WingetJaInstalado = unchecked((int)0x8A150061);

        // DISM e instaladores: concluído, mas exige reiniciar
        private const int ReinicioNecessario = 3010;

        private readonly bool _isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        private readonly ProcessRunner _runner;
        private readonly LimpezaService _limpeza = new();

        public AutomationService(ProcessRunner runner) => _runner = runner;

        // --- MÉTODOS DE INTERFACE (MENUS) ---

        public void ExibirMenuOtimizacoes()
        {
            AnsiConsole.Clear();
            // Título padronizado com Figlet
            AnsiConsole.Write(new FigletText("Otimizacao").Centered().Color(Color.Cyan1));
            AnsiConsole.WriteLine();

            var escolha = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("[yellow]Selecione a otimização desejada (Exclusivo Windows):[/]")
                    .AddChoices(new[] { 
                        "Limpeza de Disco", 
                        "Reparo (SFC/DISM)", 
                        "Ativar Desempenho Máximo", 
                        "Status da Licença do Windows", 
                        "Voltar" 
                    }));

            switch (escolha)
            {
                case "Limpeza de Disco":
                    LimparArquivosTemporarios();
                    break;
                case "Reparo (SFC/DISM)":
                    RepararSistema();
                    break;
                case "Ativar Desempenho Máximo":
                    AtivarDesempenhoMaximo();
                    break;
                case "Status da Licença do Windows":
                    ExibirStatusLicenca();
                    break;
            }

            if (escolha != "Voltar")
            {
                AnsiConsole.MarkupLine("\n[grey]Pressione qualquer tecla para voltar ao menu...[/]");
                Console.ReadKey();
                ExibirMenuOtimizacoes();
            }
        }

        public void InstalarSoftwares()
        {
            if (!_isWindows)
            {
                AnsiConsole.MarkupLine("[red]A instalação via Winget só está disponível no Windows.[/]");
                AnsiConsole.MarkupLine("[yellow]Dica: No Linux, use o gerenciador de pacotes do seu sistema (apt).[/]");
                Console.ReadKey();
                return;
            }

            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText("Instalar").Centered().Color(Color.Green));
            AnsiConsole.WriteLine();

            var opcoesMenu = new List<string> 
            { 
                "[red]<- Voltar ao Menu Anterior[/]",
                "[cyan]▲ INSTALAR TUDO DA LISTA[/]"
            };
            opcoesMenu.AddRange(_programasDisponiveis.Keys);

            var selecionados = AnsiConsole.Prompt(
                new MultiSelectionPrompt<string>()
                    .Title("Selecione os programas que deseja [green]instalar[/]")
                    .NotRequired()
                    .PageSize(15)
                    .InstructionsText("[grey]([blue]<espaço>[/] p/ selecionar, [green]<enter>[/] p/ confirmar)[/]")
                    .AddChoices(opcoesMenu));

            if (selecionados.Contains("[red]<- Voltar ao Menu Anterior[/]") || selecionados.Count == 0) return;

            IEnumerable<string> listaParaInstalar = selecionados.Contains("[cyan]▲ INSTALAR TUDO DA LISTA[/]") 
                ? _programasDisponiveis.Keys 
                : selecionados;

            int sucessos = 0, falhas = 0;
            foreach (var nome in listaParaInstalar)
            {
                if (_programasDisponiveis.TryGetValue(nome, out string? id))
                {
                    if (ExecutarInstalacaoWinget(nome, id)) sucessos++;
                    else falhas++;
                }
            }

            AnsiConsole.MarkupLine($"\n[green]{sucessos} concluído(s)[/], [{(falhas > 0 ? "red" : "grey")}]{falhas} com falha[/].");
            if (falhas > 0) MostrarCaminhoLog();
            Console.ReadKey();
        }

        public void DiagnosticoRede()
        {
            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText("Rede").Centered().Color(Color.Blue));
            AnsiConsole.WriteLine();

            var comando = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("[yellow]Selecione o teste ou ação de rede:[/]")
                    .PageSize(10)
                    .AddChoices(new[] {
                        "Teste de Latência (Ping 8.8.8.8)",
                        "Rastrear Rota (Tracert/Traceroute)",
                        "Teste de Gateway Local (Ping Roteador)",
                        "Verificar DNS (NSLookup)",
                        "Limpar Cache DNS (Flush DNS)",
                        "Informações de Interface (IPConfig/IP A)",
                        "Voltar"
                    }));

            if (comando == "Voltar") return;

            string opcaoQuantidade = _isWindows ? "-n" : "-c";
            string[] cmdExecutar = comando switch
            {
                "Teste de Latência (Ping 8.8.8.8)" => ["ping", "8.8.8.8", opcaoQuantidade, "10"],
                "Rastrear Rota (Tracert/Traceroute)" => [_isWindows ? "tracert" : "traceroute", "8.8.8.8"],
                // Tenta o IP padrão mais comum, mas o ideal seria buscar o gateway dinamicamente
                "Teste de Gateway Local (Ping Roteador)" => ["ping", "192.168.1.1", opcaoQuantidade, "5"],
                "Verificar DNS (NSLookup)" => ["nslookup", "google.com"],
                "Limpar Cache DNS (Flush DNS)" => _isWindows ? ["ipconfig", "/flushdns"] : ["sudo", "resolvectl", "flush-caches"],
                _ => _isWindows ? ["ipconfig", "/all"] : ["ip", "a"]
            };

            AnsiConsole.MarkupLine($"\n[yellow]Executando:[/] [white]{string.Join(' ', cmdExecutar)}[/]\n");

            // O flush no Windows roda silencioso; os demais mostram a saída em tempo real
            if (comando == "Limpar Cache DNS (Flush DNS)" && _isWindows)
            {
                MostrarResultado(_runner.Executar(cmdExecutar[0], cmdExecutar[1..]), "Cache DNS limpo com sucesso!", "Não foi possível limpar o cache DNS");
            }
            else
            {
                var resultado = _runner.ExecutarInterativo(cmdExecutar[0], cmdExecutar[1..]);
                if (!resultado.Sucesso)
                    AnsiConsole.MarkupLine($"\n[yellow]O comando terminou com problema: {Markup.Escape(resultado.Motivo)}[/]");
            }

            AnsiConsole.MarkupLine("\n[grey]Pressione qualquer tecla para voltar ao menu de redes...[/]");
            Console.ReadKey();
            DiagnosticoRede(); // Retorna ao menu de redes
        }

        // --- LÓGICA DE EXECUÇÃO ---

        private bool ExecutarInstalacaoWinget(string nome, string id)
        {
            var resultado = AnsiConsole.Status().Start($"Instalando [bold blue]{nome}[/]...", _ =>
                _runner.Executar("winget",
                    ["install", "--id", id, "--exact", "--source", "winget", "--silent", "--disable-interactivity",
                     "--accept-package-agreements", "--accept-source-agreements"],
                    TimeSpan.FromMinutes(60), Encoding.UTF8));

            if (resultado.Sucesso)
            {
                AnsiConsole.MarkupLine($"[[[green]OK[/]]] {nome} instalado.");
                return true;
            }

            if (resultado.CodigoSaida is WingetSemAtualizacao or WingetJaInstalado)
            {
                AnsiConsole.MarkupLine($"[[[green]OK[/]]] {nome} já estava instalado.");
                return true;
            }

            AnsiConsole.MarkupLine($"[[[red]ERRO[/]]] Falha em {nome}: {Markup.Escape(resultado.Motivo)}");
            return false;
        }

        public void LimparArquivosTemporarios()
        {
            if (!_isWindows)
            {
                if (Tela.Confirmar("Limpar o cache de pacotes do APT?", false))
                    MostrarResultado(_runner.ExecutarInterativo("sudo", "apt-get", "clean"), "Limpeza concluída!", "A limpeza falhou");
                return;
            }

            var pastas = LimpezaService.PastasTemporarias();
            var previa = AnsiConsole.Status().Start("Calculando o que pode ser limpo...", _ =>
                pastas.Select(p => (Pasta: p, Dados: _limpeza.Calcular(p))).ToList());

            var table = new Table().Border(TableBorder.Rounded).AddColumns("Pasta", "Arquivos", "Tamanho");
            foreach (var (pasta, dados) in previa)
                table.AddRow(Markup.Escape(pasta), dados.Arquivos.ToString(), FormatarMb(dados.Bytes));
            AnsiConsole.Write(table);
            AnsiConsole.MarkupLine("[grey]Arquivos das últimas 24 horas são preservados.[/]");

            if (previa.Sum(p => p.Dados.Arquivos) == 0)
            {
                AnsiConsole.MarkupLine("[green]Não há temporários antigos para limpar.[/]");
            }
            else if (Tela.Confirmar("Apagar esses arquivos?", false))
            {
                var resultados = AnsiConsole.Status().Start("Limpando temporários...", _ => pastas.Select(_limpeza.Limpar).ToList());
                string resumo = $"{resultados.Sum(r => r.Arquivos)} arquivo(s) apagado(s), {FormatarMb(resultados.Sum(r => r.Bytes))} liberados, {resultados.Sum(r => r.Ignorados)} em uso ou sem permissão";
                _runner.Registrar($"LIMPEZA {string.Join("; ", pastas)}: {resumo}");
                AnsiConsole.MarkupLine($"[green]Limpeza concluída:[/] {resumo}.");
            }

            const string naoAbrir = "Não abrir";
            var discos = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name);
            var escolha = AnsiConsole.Prompt(new SelectionPrompt<string>()
                .Title("\n[yellow]Abrir também a Limpeza de Disco do Windows em qual disco?[/]")
                .AddChoices(discos.Prepend(naoAbrir)));

            if (escolha != naoAbrir)
            {
                AnsiConsole.MarkupLine("[grey]Escolha o que limpar na janela do Windows e feche-a para continuar...[/]");
                MostrarResultado(_runner.ExecutarInterativo("cleanmgr.exe", "/d", escolha[..2]), "Limpeza de Disco do Windows encerrada.", "Não foi possível executar a Limpeza de Disco");
            }
        }

        public void RepararSistema()
        {
            if (!_isWindows) return;
            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText("Reparo").Centered().Color(Color.Cyan1));
            AnsiConsole.MarkupLine("[grey]Pode levar mais de 30 minutos. Não feche a janela.[/]\n");

            // O DISM vem primeiro: ele repara a imagem que o SFC usa como fonte
            var limite = TimeSpan.FromHours(3);
            var dism = AnsiConsole.Status().Start("DISM RestoreHealth...", _ =>
                _runner.Executar("dism.exe", ["/online", "/cleanup-image", "/restorehealth"], limite));
            if (dism.CodigoSaida == ReinicioNecessario)
                AnsiConsole.MarkupLine("[yellow]DISM concluído. Reinicie o computador para finalizar.[/]");
            else
                MostrarResultado(dism, "DISM concluído.", "O DISM falhou");

            // O SFC escreve em UTF-16 quando a saída é redirecionada
            var sfc = AnsiConsole.Status().Start("SFC Scannow...", _ =>
                _runner.Executar("sfc.exe", ["/scannow"], limite, Encoding.Unicode));
            MostrarResultado(sfc, "SFC concluído.", "O SFC encontrou problemas ou não terminou");

            // A última linha do SFC diz se havia arquivos corrompidos e se foram reparados
            var linhas = sfc.Saida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var linha in linhas.TakeLast(3)) AnsiConsole.MarkupLine($"[grey]{Markup.Escape(linha)}[/]");
        }

        public void AtivarDesempenhoMaximo()
        {
            if (!_isWindows) return;
            const string guidModelo = "e9a42b02-d5df-448d-aa00-03f14749eb61";
            const string padraoGuid = @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}";

            // Reaproveita o plano se ele já existir, para não criar uma cópia a cada execução
            var lista = _runner.Executar("powercfg.exe", ["/list"]);
            var existente = Regex.Match(lista.Saida, $@"({padraoGuid})\s+\((?:Desempenho M.ximo|Ultimate Performance)\)", RegexOptions.IgnoreCase);
            string guid = existente.Groups[1].Value;

            if (!existente.Success)
            {
                // A cópia recebe um GUID novo, e é ele que precisa ser ativado
                var copia = _runner.Executar("powercfg.exe", ["-duplicatescheme", guidModelo]);
                var novo = Regex.Match(copia.Saida, padraoGuid);
                if (!copia.Sucesso || !novo.Success)
                {
                    MostrarFalha("Não foi possível criar o plano Desempenho Máximo", copia);
                    return;
                }
                guid = novo.Value;
            }

            MostrarResultado(_runner.Executar("powercfg.exe", ["/setactive", guid]), "Desempenho Máximo ativado!", "Não foi possível ativar o plano");
        }

        public void ExibirStatusLicenca()
        {
            if (!_isWindows) return;
            string script = Path.Combine(Environment.SystemDirectory, "slmgr.vbs");
            var resultado = AnsiConsole.Status().Start("Consultando a licença...", _ =>
                _runner.Executar("cscript.exe", ["//nologo", script, "/xpr"]));

            if (resultado.Sucesso) AnsiConsole.WriteLine(resultado.Saida);
            else MostrarFalha("Não foi possível consultar a licença", resultado);
        }

        // --- MENSAGENS ---

        private void MostrarResultado(ResultadoProcesso resultado, string sucesso, string falha)
        {
            if (resultado.Sucesso) AnsiConsole.MarkupLine($"[green]{Markup.Escape(sucesso)}[/]");
            else MostrarFalha(falha, resultado);
        }

        private void MostrarFalha(string mensagem, ResultadoProcesso resultado)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(mensagem)}:[/] {Markup.Escape(resultado.Motivo)}");
            MostrarCaminhoLog();
        }

        private void MostrarCaminhoLog() => AnsiConsole.MarkupLine($"[grey]Detalhes no log: {Markup.Escape(_runner.CaminhoLog)}[/]");

        private static string FormatarMb(long bytes) => $"{bytes / (1024.0 * 1024.0):N1} MB";
    }
}
