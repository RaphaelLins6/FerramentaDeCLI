using System.Management;
using System.Runtime.Versioning;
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

        public HardwareService(ProcessRunner runner) => _runner = runner;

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
                var detalhe = detalhes.GetValueOrDefault(disco["Index"]?.ToString() ?? "") ?? new DetalheDisco("tipo não informado", null, null, null);
                discos.Add(new DiscoInfo(
                    disco["Model"]?.ToString() ?? "Desconhecido",
                    detalhe.Tipo,
                    FormatarTamanhoDisco(Convert.ToUInt64(disco["Size"] ?? 0)),
                    disco["Status"]?.ToString() ?? "N/A",
                    detalhe.Saude,
                    setores.TryGetValue(disco["PNPDeviceID"]?.ToString() ?? "", out uint valor) ? valor : null,
                    detalhe.Temperatura,
                    detalhe.HorasDeUso));
            }
            return discos;
        }

        // Saude: 0 = saudável, 1 = alerta, 2 = com defeito
        private record DetalheDisco(string Tipo, int? Saude, int? Temperatura, long? HorasDeUso);

        // Número do disco -> detalhes informados pelo próprio Windows
        private static Dictionary<string, DetalheDisco> LerDetalhesDosDiscos()
        {
            const int barramentoUsb = 7, barramentoNvme = 17;
            var detalhes = new Dictionary<string, DetalheDisco>();
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk");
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
                    var (temperatura, horas) = LerContadores(disco);
                    detalhes[disco["DeviceId"]?.ToString() ?? ""] = new DetalheDisco(tipo, saude, temperatura, horas);
                }
            }
            catch (ManagementException) { /* Sem essa consulta, tipo e saúde aparecem como não informados */ }
            return detalhes;
        }

        // Zero significa que o disco não informa o valor
        private static (int? Temperatura, long? Horas) LerContadores(ManagementObject disco)
        {
            try
            {
                foreach (ManagementObject contador in disco.GetRelated("MSFT_StorageReliabilityCounter"))
                {
                    int temperatura = Convert.ToInt32(contador["Temperature"] ?? 0);
                    long horas = Convert.ToInt64(contador["PowerOnHours"] ?? 0);
                    return (temperatura > 0 ? temperatura : null, horas > 0 ? horas : null);
                }
            }
            catch (ManagementException) { /* Exige administrador e nem todo disco oferece */ }
            return (null, null);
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

        public static List<(string Banco, ulong Gb, string Velocidade)> LerPentes() =>
            Wmi.Consultar("SELECT BankLabel, DeviceLocator, Capacity, Speed FROM Win32_PhysicalMemory")
                .Select(ram => (
                    $"{ram["DeviceLocator"]} {ram["BankLabel"]}".Trim(),
                    Convert.ToUInt64(ram["Capacity"] ?? 0) / (1024 * 1024 * 1024),
                    ram["Speed"] is { } velocidade ? $"{velocidade} MHz" : "Não informada"))
                .ToList();
    }
}
