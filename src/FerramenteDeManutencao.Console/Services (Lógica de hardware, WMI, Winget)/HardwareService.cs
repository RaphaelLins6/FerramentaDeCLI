using System.Management;
using System.Runtime.Versioning;
using Spectre.Console;
using ToolManutencao.Commands;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using ToolManutencao.Models;

namespace ToolManutencao.Services
{
    [SupportedOSPlatform("windows")]
    public class HardwareService
    {
        private readonly bool _isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        private readonly ProcessRunner _runner;

        private readonly EventosService _eventos;

        public HardwareService(ProcessRunner runner, EventosService eventos)
        {
            _runner = runner;
            _eventos = eventos;
        }

        public Table GetHardwareTable()
        {
            var table = new Table().Border(TableBorder.Rounded);
            table.AddColumn("[bold blue]Componente[/]");
            table.AddColumn("[bold blue]Detalhes[/]");

            foreach (var (componente, detalhes) in LerHardware())
                table.AddRow(componente, Markup.Escape(detalhes));

            return table;
        }

        public List<(string Componente, string Detalhes)> LerHardware()
        {
            var linhas = new List<(string, string)>();
            if (_isWindows) ObterDadosWindows(linhas);
            else ObterDadosLinux(linhas);
            return linhas;
        }

        private void ObterDadosWindows(List<(string, string)> linhas)
        {
            // 1. SO
            using var searcherOS = new ManagementObjectSearcher("Select Caption From Win32_OperatingSystem");
            foreach (ManagementObject obj in searcherOS.Get())
            {
                linhas.Add(("SO", obj["Caption"]?.ToString() ?? "N/A"));
            }

            // 2. Processador
            using var searcherProcessor = new ManagementObjectSearcher("select Name from Win32_Processor");
            foreach (ManagementObject obj in searcherProcessor.Get())
            {
                linhas.Add(("Processador", obj["Name"]?.ToString() ?? "N/A"));
            }

            // 3. Memória RAM e Tipo DDR
            using var searcherRAM = new ManagementObjectSearcher("Select Capacity, Speed, MemoryType, SMBIOSMemoryType From Win32_PhysicalMemory");
            string ddrTipo = "RAM";
            double totalCapacity = 0;

            foreach (ManagementObject obj in searcherRAM.Get())
            {
                totalCapacity += Convert.ToDouble(obj["Capacity"]);
                
                // O SMBIOSMemoryType é o padrão mais moderno para detectar DDR4/DDR5
                uint typeCode = Enumerable.Range(0, 1).Select(_ => {
                    var t = obj["SMBIOSMemoryType"];
                    return t != null ? Convert.ToUInt32(t) : 0;
                }).First();

                ddrTipo = typeCode switch
                {
                    20 => "DDR",
                    21 => "DDR2",
                    24 => "DDR3",
                    26 => "DDR4",
                    34 => "DDR5",
                    _ => "DDR" 
                };
            }

            double ramGb = totalCapacity / (1024.0 * 1024.0 * 1024.0);
            linhas.Add(("Memória RAM", $"{Math.Ceiling(ramGb)} GB {ddrTipo}"));

            // 4. Armazenamento (HDD, SSD, NVMe)
            foreach (var disco in LerDiscos())
                linhas.Add(("Disco", $"{disco.Modelo} ({disco.Tipo}) - {disco.Tamanho}"));

            // 5. GPU (Placa de Vídeo)
            using var searcherGPU = new ManagementObjectSearcher("Select Name, AdapterRAM From Win32_VideoController");
            foreach (ManagementObject obj in searcherGPU.Get())
            {
                string nomeGpu = obj["Name"]?.ToString() ?? "N/A";
                
                // O AdapterRAM tem 32 bits e para em 4 GB; o registro guarda o valor real
                long bytesGpu = LerVramDoRegistro(nomeGpu) ?? Convert.ToInt64(obj["AdapterRAM"] ?? 0);
                double vramGb = bytesGpu / (1024.0 * 1024.0 * 1024.0);

                string infoVram = vramGb >= 1 ? $" ({Math.Round(vramGb, 0)} GB VRAM)" : "";
                linhas.Add(("GPU", $"{nomeGpu}{infoVram}"));
            }
        }

        // Capacidade como vem no rótulo do fabricante (1 GB = 1.000.000.000 bytes)
        public static string FormatarTamanhoDisco(ulong bytes)
        {
            double gb = bytes / 1e9;
            return gb >= 995 ? $"{Math.Round(gb / 1000, 1)} TB" : $"{Math.Round(gb, 0)} GB";
        }

        public List<DiscoInfo> LerDiscos()
        {
            var detalhes = LerDetalhesDosDiscos();
            var setores = LerSetoresRealocados();
            var discos = new List<DiscoInfo>();

            using var searcher = new ManagementObjectSearcher("SELECT Index, Model, Status, Size, PNPDeviceID FROM Win32_DiskDrive");
            foreach (ManagementObject disco in searcher.Get())
            {
                var (tipo, saude) = detalhes.GetValueOrDefault(disco["Index"]?.ToString() ?? "", ("tipo não informado", null));
                discos.Add(new DiscoInfo(
                    disco["Model"]?.ToString() ?? "Desconhecido",
                    tipo,
                    FormatarTamanhoDisco(Convert.ToUInt64(disco["Size"] ?? 0)),
                    disco["Status"]?.ToString() ?? "N/A",
                    saude,
                    setores.TryGetValue(disco["PNPDeviceID"]?.ToString() ?? "", out uint valor) ? valor : null));
            }
            return discos;
        }

        // Número do disco -> tipo e saúde (0 = saudável, 1 = alerta, 2 = com defeito) informados pelo próprio Windows
        private static Dictionary<string, (string Tipo, int? Saude)> LerDetalhesDosDiscos()
        {
            const int barramentoUsb = 7, barramentoNvme = 17;
            var detalhes = new Dictionary<string, (string, int?)>();
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, MediaType, BusType, HealthStatus FROM MSFT_PhysicalDisk");
                foreach (ManagementObject disco in searcher.Get())
                {
                    string tipo = (Convert.ToInt32(disco["BusType"] ?? 0), Convert.ToInt32(disco["MediaType"] ?? 0)) switch
                    {
                        (barramentoNvme, _) => "NVMe",
                        (_, 3) => "HDD",
                        (_, 4) => "SSD",
                        (barramentoUsb, _) => "USB",
                        _ => "tipo não informado"
                    };
                    int? saude = disco["HealthStatus"] is { } valor ? Convert.ToInt32(valor) : null;
                    detalhes[disco["DeviceId"]?.ToString() ?? ""] = (tipo, saude);
                }
            }
            catch (ManagementException) { /* Sem essa consulta, tipo e saúde aparecem como não informados */ }
            return detalhes;
        }

        private static long? LerVramDoRegistro(string nomeGpu)
        {
            using var classe = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (classe == null) return null;

            foreach (var nome in classe.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)))
            {
                using var placa = classe.OpenSubKey(nome);
                if (placa?.GetValue("DriverDesc") as string == nomeGpu && placa.GetValue("HardwareInformation.qwMemorySize") is long bytes)
                    return bytes;
            }
            return null;
        }

        private void ObterDadosLinux(List<(string, string)> linhas)
        {
            // 1. SO
            if (File.Exists("/etc/os-release"))
            {
                var osInfo = File.ReadAllLines("/etc/os-release")
                    .FirstOrDefault(l => l.StartsWith("PRETTY_NAME="))?
                    .Replace("PRETTY_NAME=", "").Replace("\"", "");
                linhas.Add(("SO", osInfo ?? "Linux"));
            }

            // 2. Processador
            if (File.Exists("/proc/cpuinfo"))
            {
                var cpuLine = File.ReadAllLines("/proc/cpuinfo")
                    .FirstOrDefault(l => l.StartsWith("model name"))?
                    .Split(':').Last().Trim();
                linhas.Add(("Processador", cpuLine ?? "N/A"));
            }

            // 3. Memória RAM
            if (File.Exists("/proc/meminfo"))
            {
                var memLine = File.ReadAllLines("/proc/meminfo")
                    .FirstOrDefault(l => l.StartsWith("MemTotal"));
                if (memLine != null)
                {
                    var totalKb = double.Parse(System.Text.RegularExpressions.Regex.Match(memLine, @"\d+").Value);
                    var totalGb = Math.Ceiling(totalKb / (1024 * 1024));
                    linhas.Add(("Memória RAM", $"{totalGb} GB"));
                }
            }

            // 4. Discos no Linux
            var drives = DriveInfo.GetDrives().Where(d => d.IsReady);
            foreach (var drive in drives)
            {
                try 
                {
                    double totalSize = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                    linhas.Add(("Disco (Montado)", $"{drive.Name} - {Math.Round(totalSize, 0)} GB"));
                }
                catch (UnauthorizedAccessException)
                {
                    // Ignora discos que o usuário atual não tem permissão para ler o tamanho
                    continue; 
                }
                catch (IOException)
                {
                    // Ignora erros de operação não permitida (comum em sistemas de arquivos virtuais)
                    continue;
                }
            }

            // 5. GPU (Linux)
            try
            {
                // Tenta listar dispositivos de vídeo via barramento PCI
                var gpuDevices = Directory.GetDirectories("/sys/bus/pci/devices");
                bool gpuEncontrada = false;

                foreach (var dev in gpuDevices)
                {
                    string classFile = Path.Combine(dev, "class");
                    if (File.Exists(classFile))
                    {
                        string classId = File.ReadAllText(classFile).Trim();
                        // 0x030000 é a classe para Display Controller (GPU)
                        if (classId.StartsWith("0x0300"))
                        {
                            // Tenta ler o arquivo de 'uevent' que costuma conter o driver ou ID
                            string ueventPath = Path.Combine(dev, "uevent");
                            if (File.Exists(ueventPath))
                            {
                                var driverLine = File.ReadAllLines(ueventPath)
                                    .FirstOrDefault(l => l.StartsWith("DRIVER="))?
                                    .Split('=').Last();

                                linhas.Add(("GPU", $"Dispositivo PCI ({driverLine ?? "Genérico"})"));
                                gpuEncontrada = true;
                                break;
                            }
                        }
                    }
                }

                if (!gpuEncontrada)
                {
                    // Alternativa via comando shell rápido caso o sysfs falhe
                    var process = new System.Diagnostics.Process
                    {
                        StartInfo = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "/bin/bash",
                            Arguments = "-c \"lspci | grep -i vga | cut -d ':' -f3\"",
                            RedirectStandardOutput = true,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        }
                    };
                    process.Start();
                    string result = process.StandardOutput.ReadToEnd().Trim();
                    if (!string.IsNullOrEmpty(result)) linhas.Add(("GPU", result));
                    else linhas.Add(("GPU", "Não detectada"));
                }
            }
            catch
            {
                linhas.Add(("GPU", "Erro ao detectar"));
            }
        }

        public void ExibirMenuTestes()
        {
            bool voltar = false;
            while (!voltar)
            {
                AnsiConsole.Clear();
                AnsiConsole.Write(new FigletText("Testes").Centered().Color(Color.Yellow));
                AnsiConsole.WriteLine();

                var opt = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("[yellow]Selecione o teste desejado:[/]")
                        .AddChoices("Saúde dos Discos (S.M.A.R.T)", "Saúde da Memória RAM", "Voltar"));

                switch (opt)
                {
                    case "Saúde dos Discos (S.M.A.R.T)":
                        ExibirSaudeDiscos();
                        AnsiConsole.MarkupLine("\n[grey]Pressione qualquer tecla para voltar...[/]");
                        Console.ReadKey();
                        break;

                    case "Saúde da Memória RAM":
                        VerificarSaudeRAM();
                        AnsiConsole.MarkupLine("\n[grey]Pressione qualquer tecla para voltar...[/]");
                        Console.ReadKey();
                        break;

                    case "Voltar":
                        voltar = true;
                        break;
                }
            }
        }

        public void ExibirSaudeDiscos()
        {
            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText("Saude Disco").Centered().Color(Color.Blue1));
            AnsiConsole.Write(new Rule("[yellow]Teste de Integridade de Disco (S.M.A.R.T)[/]").RuleStyle("grey").Justify(Justify.Left));

            try
            {
                var discos = LerDiscos();

                if (discos.Count == 0)
                {
                    AnsiConsole.MarkupLine("[yellow]Nenhum disco detectado.[/]");
                    return;
                }

                var table = new Table().Border(TableBorder.Rounded).Expand();
                table.AddColumn("[bold]Modelo[/]");
                table.AddColumn(new TableColumn("[bold]Status Geral[/]").Centered());
                table.AddColumn(new TableColumn("[bold]Bad Blocks (Realocados)[/]").Centered());
                table.AddColumn(new TableColumn("[bold]Tamanho[/]").Centered());

                foreach (var disco in discos)
                {
                    var avaliacao = DiagnosticoService.AvaliarDisco(disco);
                    string statusFormatado = avaliacao.Nivel switch
                    {
                        Nivel.Ok => "[green]Sem alertas[/]",
                        Nivel.Atencao => "[yellow]Atenção[/]",
                        Nivel.Critico => "[red]FALHA IMINENTE[/]",
                        _ => "[grey]Não informado[/]"
                    };

                    // Ausência de leitura não é o mesmo que zero
                    string badBlockDisplay = disco.SetoresRealocados switch
                    {
                        null => "[yellow]Não disponível[/]",
                        0 => "[green]0[/]",
                        _ => $"[red]{disco.SetoresRealocados}[/]"
                    };

                    table.AddRow(Markup.Escape(disco.Modelo), statusFormatado, badBlockDisplay, disco.Tamanho);
                }

                AnsiConsole.Write(table);
                if (discos.Any(d => d.SetoresRealocados == null))
                    AnsiConsole.MarkupLine("[grey]\"Não disponível\": o disco não informa esse contador ao Windows (comum em NVMe e USB) ou falta permissão de administrador.[/]");

                var desejaExplicacao = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("\n[cyan]Deseja ver uma explicação sobre Bad Blocks?[/]")
                        .AddChoices("Sim", "Não")) == "Sim";

                if (desejaExplicacao)
                {
                    AnsiConsole.MarkupLine("\n[grey]INFO:[/] [white]Bad Blocks (Setores Realocados)[/] indicam que o disco encontrou erros físicos e moveu os dados para uma área de reserva.");
                    AnsiConsole.MarkupLine("[grey]DICA:[/] Se o número estiver acima de [red]0[/] e subindo, faça backup dos seus dados imediatamente.");
                }
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine($"[red]Erro ao acessar dados de disco:[/] {Markup.Escape(ex.Message)}");
            }
        }

        // PNPDeviceID -> setores realocados, só para os discos que informam o contador
        private Dictionary<string, uint> LerSetoresRealocados()
        {
            var setores = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData");
                foreach (ManagementObject data in searcher.Get())
                {
                    if (data["VendorSpecific"] is not byte[] bruto) continue;
                    // O InstanceName é o PNPDeviceID seguido de "_0"
                    string pnpId = Regex.Replace(data["InstanceName"]?.ToString() ?? "", @"_\d+$", "");
                    if (SmartParser.LerValorBruto(bruto, SmartParser.SetoresRealocados) is uint valor) setores[pnpId] = valor;
                }
            }
            catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                _runner.Registrar($"FALHA   Leitura S.M.A.R.T.: {ex.Message}");
            }
            return setores;
        }

        public void VerificarSaudeRAM()
        {
            AnsiConsole.Clear();
            // Título Figlet para padronizar o visual
            AnsiConsole.Write(new FigletText("Saude RAM").Centered().Color(Color.Green1));
            AnsiConsole.Write(new Rule("[yellow]Analise de Integridade da Memoria[/]").LeftJustified());

            try
            {
                // Usando Win32_PhysicalMemory para maior compatibilidade com DDR4/DDR5
                using var searcher = new ManagementObjectSearcher("SELECT BankLabel, Capacity, Speed, MemoryType, FormFactor FROM Win32_PhysicalMemory");
                
                var table = new Table().Border(TableBorder.Rounded).Expand();
                table.AddColumn("Slot/Banco");
                table.AddColumn(new TableColumn("Capacidade").Centered());
                table.AddColumn(new TableColumn("Velocidade").Centered());
                table.AddColumn(new TableColumn("Status (Hardware)").Centered());

                var pentes = searcher.Get();
                if (pentes.Count == 0)
                {
                    AnsiConsole.MarkupLine("[yellow]Nenhum pente de memoria fisica detectado pelo WMI.[/]");
                    return;
                }

                foreach (ManagementObject ram in pentes)
                {
                    string banco = ram["BankLabel"]?.ToString() ?? "N/A";
                    ulong bytes = Convert.ToUInt64(ram["Capacity"] ?? 0);
                    string velocidade = ram["Speed"]?.ToString() ?? "--";

                    // Aparecer aqui só prova que o pente foi reconhecido, não que está sem defeito
                    string statusFormatado = "[blue]Detectada[/]";

                    table.AddRow(Markup.Escape(banco), $"{bytes / (1024 * 1024 * 1024)} GB", $"{velocidade} MHz", statusFormatado);
                }

                AnsiConsole.Write(table);

                ExibirErrosWhea();
                AnsiConsole.MarkupLine("\n[grey]INFO:[/] [blue]Detectada[/] significa apenas que a placa-mãe reconheceu o pente. Só um teste de memória confirma se há defeito.");

                if (Tela.Confirmar("Abrir o Diagnóstico de Memória do Windows? (exige reiniciar o computador)", false))
                {
                    AnsiConsole.MarkupLine("[grey]Salve seus trabalhos: a janela do Windows pergunta se deseja reiniciar agora ou depois.[/]");
                    var resultado = _runner.ExecutarInterativo("mdsched.exe");
                    if (!resultado.Sucesso)
                        AnsiConsole.MarkupLine($"[yellow]O diagnóstico não foi concluído: {Markup.Escape(resultado.Motivo)}[/]");
                }
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine($"[red]Erro ao acessar dados da RAM:[/] {Markup.Escape(ex.Message)}");
            }
        }

        // Erros que o próprio hardware reportou ao Windows nos últimos 30 dias
        private void ExibirErrosWhea()
        {
            int total;
            try { total = _eventos.Contar("Microsoft-Windows-WHEA-Logger", "Level=1 or Level=2 or Level=3"); }
            catch (InvalidOperationException ex)
            {
                AnsiConsole.MarkupLine($"[yellow]Erros de hardware: {Markup.Escape(ex.Message)}[/]");
                return;
            }

            AnsiConsole.MarkupLine(total == 0
                ? "[green]Nenhum erro de hardware (WHEA) registrado nos últimos 30 dias.[/]"
                : $"[red]{EventosService.Formatar(total)} erro(s) de hardware (WHEA) nos últimos 30 dias.[/] [grey]Podem vir da RAM, da CPU ou de placas PCIe.[/]");
        }
    }
}