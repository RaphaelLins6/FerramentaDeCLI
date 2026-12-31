using System.Management;
using System.Runtime.Versioning;
using Spectre.Console;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ToolManutencao.Services
{
    [SupportedOSPlatform("windows")]
    public class HardwareService
    {
        private readonly bool _isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        private readonly ProcessRunner _runner;

        public HardwareService(ProcessRunner runner) => _runner = runner;

        public Table GetHardwareTable()
        {
            var table = new Table().Border(TableBorder.Rounded);
            table.AddColumn("[bold blue]Componente[/]");
            table.AddColumn("[bold blue]Detalhes[/]");

            if (_isWindows)
            {
                ObterDadosWindows(table);
            }
            else
            {
                ObterDadosLinux(table);
            }

            return table;
        }

        private void ObterDadosWindows(Table table)
        {
            // 1. SO
            using var searcherOS = new ManagementObjectSearcher("Select Caption From Win32_OperatingSystem");
            foreach (ManagementObject obj in searcherOS.Get())
            {
                table.AddRow("SO", obj["Caption"]?.ToString() ?? "N/A");
            }

            // 2. Processador
            using var searcherProcessor = new ManagementObjectSearcher("select Name from Win32_Processor");
            foreach (ManagementObject obj in searcherProcessor.Get())
            {
                table.AddRow("Processador", obj["Name"]?.ToString() ?? "N/A");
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
            table.AddRow("Memória RAM", $"{Math.Ceiling(ramGb)} GB {ddrTipo}");

            // 4. Armazenamento (HDD, SSD, NVMe)
            var tipos = LerTiposDeDisco();
            using var searcherDisk = new ManagementObjectSearcher("Select Index, Model, Size From Win32_DiskDrive");
            foreach (ManagementObject obj in searcherDisk.Get())
            {
                string modelo = obj["Model"]?.ToString() ?? "Desconhecido";
                string tipo = tipos.GetValueOrDefault(obj["Index"]?.ToString() ?? "", "tipo não informado");
                table.AddRow("Disco", Markup.Escape($"{modelo} ({tipo}) - {FormatarTamanhoDisco(Convert.ToUInt64(obj["Size"] ?? 0))}"));
            }

            // 5. GPU (Placa de Vídeo)
            using var searcherGPU = new ManagementObjectSearcher("Select Name, AdapterRAM From Win32_VideoController");
            foreach (ManagementObject obj in searcherGPU.Get())
            {
                string nomeGpu = obj["Name"]?.ToString() ?? "N/A";
                
                // O AdapterRAM tem 32 bits e para em 4 GB; o registro guarda o valor real
                long bytesGpu = LerVramDoRegistro(nomeGpu) ?? Convert.ToInt64(obj["AdapterRAM"] ?? 0);
                double vramGb = bytesGpu / (1024.0 * 1024.0 * 1024.0);

                string infoVram = vramGb >= 1 ? $" ({Math.Round(vramGb, 0)} GB VRAM)" : "";
                table.AddRow("GPU", Markup.Escape($"{nomeGpu}{infoVram}"));
            }
        }

        // Capacidade como vem no rótulo do fabricante (1 GB = 1.000.000.000 bytes)
        public static string FormatarTamanhoDisco(ulong bytes)
        {
            double gb = bytes / 1e9;
            return gb >= 995 ? $"{Math.Round(gb / 1000, 1)} TB" : $"{Math.Round(gb, 0)} GB";
        }

        // Número do disco -> tipo informado pelo próprio Windows
        private static Dictionary<string, string> LerTiposDeDisco()
        {
            const int barramentoUsb = 7, barramentoNvme = 17;
            var tipos = new Dictionary<string, string>();
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, MediaType, BusType FROM MSFT_PhysicalDisk");
                foreach (ManagementObject disco in searcher.Get())
                {
                    string? tipo = (Convert.ToInt32(disco["BusType"] ?? 0), Convert.ToInt32(disco["MediaType"] ?? 0)) switch
                    {
                        (barramentoNvme, _) => "NVMe",
                        (_, 3) => "HDD",
                        (_, 4) => "SSD",
                        (barramentoUsb, _) => "USB",
                        _ => null
                    };
                    if (tipo != null) tipos[disco["DeviceId"]?.ToString() ?? ""] = tipo;
                }
            }
            catch (ManagementException) { /* Sem essa consulta, o tipo aparece como não informado */ }
            return tipos;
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

        private void ObterDadosLinux(Table table)
        {
            // 1. SO
            if (File.Exists("/etc/os-release"))
            {
                var osInfo = File.ReadAllLines("/etc/os-release")
                    .FirstOrDefault(l => l.StartsWith("PRETTY_NAME="))?
                    .Replace("PRETTY_NAME=", "").Replace("\"", "");
                table.AddRow("SO", osInfo ?? "Linux");
            }

            // 2. Processador
            if (File.Exists("/proc/cpuinfo"))
            {
                var cpuLine = File.ReadAllLines("/proc/cpuinfo")
                    .FirstOrDefault(l => l.StartsWith("model name"))?
                    .Split(':').Last().Trim();
                table.AddRow("Processador", cpuLine ?? "N/A");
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
                    table.AddRow("Memória RAM", $"{totalGb} GB");
                }
            }

            // 4. Discos no Linux
            var drives = DriveInfo.GetDrives().Where(d => d.IsReady);
            foreach (var drive in drives)
            {
                try 
                {
                    double totalSize = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                    table.AddRow("Disco (Montado)", $"{drive.Name} - {Math.Round(totalSize, 0)} GB");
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

                                table.AddRow("GPU", $"Dispositivo PCI ({driverLine ?? "Genérico"})");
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
                    if (!string.IsNullOrEmpty(result)) table.AddRow("GPU", result);
                    else table.AddRow("GPU", "Não detectada");
                }
            }
            catch
            {
                table.AddRow("GPU", "Erro ao detectar");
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
                // 1. Consulta básica de discos
                using var searcher = new ManagementObjectSearcher("SELECT Model, Status, Size, PNPDeviceID FROM Win32_DiskDrive");
                var discos = searcher.Get();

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

                var setoresPorDisco = LerSetoresRealocados();

                foreach (ManagementObject drive in discos)
                {
                    string modelo = drive["Model"]?.ToString() ?? "Desconhecido";
                    string statusRaw = drive["Status"]?.ToString() ?? "N/A";
                    string pnpId = drive["PNPDeviceID"]?.ToString() ?? "";

                    // Lógica de Status Geral
                    string statusFormatado = statusRaw.ToUpper() switch
                    {
                        "OK" => "[green]Saudável[/]",
                        "PRED FAIL" => "[red]FALHA IMINENTE[/]",
                        _ => $"[yellow]{Markup.Escape(statusRaw)}[/]"
                    };

                    // 2. Bad Blocks: ausência de leitura não é o mesmo que zero
                    string badBlockDisplay = setoresPorDisco.TryGetValue(pnpId, out uint setores)
                        ? (setores > 0 ? $"[red]{setores}[/]" : "[green]0[/]")
                        : "[yellow]Não disponível[/]";
                    if (setores > 0 && statusRaw.ToUpper() == "OK") statusFormatado = "[yellow]Atenção[/]";

                    table.AddRow(Markup.Escape(modelo), statusFormatado, badBlockDisplay, FormatarTamanhoDisco(Convert.ToUInt64(drive["Size"] ?? 0)));
                }

                AnsiConsole.Write(table);
                if (setoresPorDisco.Count < discos.Count)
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

                if (AnsiConsole.Confirm("Abrir o Diagnóstico de Memória do Windows? (exige reiniciar o computador)", false))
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
            const int maximo = 100;
            const string consulta = "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]";
            var resultado = _runner.Executar("wevtutil.exe", ["qe", "System", $"/q:{consulta}", "/f:xml", $"/c:{maximo}"]);

            if (!resultado.Sucesso)
            {
                AnsiConsole.MarkupLine($"[yellow]Não foi possível ler os erros de hardware: {Markup.Escape(resultado.Motivo)}[/]");
                return;
            }

            int total = Regex.Matches(resultado.Saida, "<Event ").Count;
            AnsiConsole.MarkupLine(total == 0
                ? "[green]Nenhum erro de hardware (WHEA) registrado nos últimos 30 dias.[/]"
                : $"[red]{total}{(total == maximo ? " ou mais" : "")} erro(s) de hardware (WHEA) nos últimos 30 dias.[/] [grey]Podem vir da RAM, da CPU ou de placas PCIe.[/]");
        }
    }
}