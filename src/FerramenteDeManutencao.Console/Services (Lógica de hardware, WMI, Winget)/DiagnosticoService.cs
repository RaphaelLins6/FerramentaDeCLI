using System.Globalization;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Microsoft.Win32;
using ToolManutencao.Models;

namespace ToolManutencao.Services
{
    /// <summary>Executa todas as verificações, só com leitura: nada é alterado no computador.</summary>
    [SupportedOSPlatform("windows")]
    public class DiagnosticoService
    {
        private const string Armazenamento = "Armazenamento", Memoria = "Memória", Estabilidade = "Estabilidade",
            Seguranca = "Segurança", Sistema = "Sistema", Rede = "Rede", Bateria = "Bateria";

        private readonly HardwareService _hardware;
        private readonly EventosService _eventos;
        private readonly ProcessRunner _runner;

        public DiagnosticoService(HardwareService hardware, EventosService eventos, ProcessRunner runner)
        {
            _hardware = hardware;
            _eventos = eventos;
            _runner = runner;
        }

        public RelatorioDiagnostico Executar(Action<string> progresso)
        {
            (string Categoria, string Nome, Func<IEnumerable<ItemDiagnostico>> Verificar)[] verificacoes =
            [
                (Armazenamento, "Saúde dos discos", VerificarDiscos),
                (Armazenamento, "Espaço livre", VerificarEspaco),
                (Memoria, "Memória RAM", VerificarMemoria),
                (Estabilidade, "Telas azuis", () => VerificarEventos("Telas azuis", "Microsoft-Windows-WER-SystemErrorReporting", "EventID=1001", Nivel.Critico, "Analisar os arquivos de despejo em C:\\Windows\\Minidump e testar a memória.")),
                (Estabilidade, "Desligamentos inesperados", () => VerificarEventos("Desligamentos inesperados", "Microsoft-Windows-Kernel-Power", "EventID=41", Nivel.Atencao, "Verificar fonte, cabo de energia, nobreak e temperatura.")),
                (Estabilidade, "Erros de hardware (WHEA)", () => VerificarEventos("Erros de hardware (WHEA)", "Microsoft-Windows-WHEA-Logger", "Level=1 or Level=2 or Level=3", Nivel.Atencao, "Testar memória, processador e placas PCIe.")),
                (Estabilidade, "Erros de disco no Windows", () => VerificarEventos("Erros de disco no Windows", "disk", "Level=1 or Level=2 or Level=3", Nivel.Atencao, "Fazer backup e verificar cabos e discos. Remover um disco USB sem ejetar também gera esses eventos.")),
                (Seguranca, "Antivírus", VerificarAntivirus),
                (Seguranca, "Firewall", VerificarFirewall),
                (Seguranca, "BitLocker", VerificarBitLocker),
                (Seguranca, "TPM", VerificarTpm),
                (Seguranca, "Inicialização segura", VerificarSecureBoot),
                (Sistema, "Ativação do Windows", VerificarLicenca),
                (Sistema, "Atualizações", VerificarAtualizacoes),
                (Sistema, "Reinicialização pendente", VerificarReinicioPendente),
                (Sistema, "Tempo ligado", VerificarTempoLigado),
                (Sistema, "Dispositivos com problema", VerificarDispositivos),
                (Sistema, "Programas na inicialização", VerificarInicializacao),
                (Rede, "Conectividade", VerificarRede),
                (Bateria, "Bateria", VerificarBateria)
            ];

            var itens = new List<ItemDiagnostico>();
            foreach (var (categoria, nome, verificar) in verificacoes)
            {
                progresso(nome);
                try
                {
                    itens.AddRange(verificar().ToList());
                }
                catch (Exception ex)
                {
                    // Uma verificação que falha não derruba as outras nem aparece como "ok"
                    _runner.Registrar($"FALHA   Diagnóstico \"{nome}\": {ex.Message}");
                    itens.Add(new ItemDiagnostico(categoria, nome, Nivel.Indisponivel, "Não foi possível verificar", "Consulte o log da ferramenta."));
                }
            }

            progresso("Dados do computador");
            var (modelo, serie) = LerIdentificacao();
            var relatorio = new RelatorioDiagnostico(DateTime.Now, Environment.MachineName, modelo, serie, _hardware.LerHardware(), itens);
            _runner.Registrar($"DIAGNÓSTICO concluído: {relatorio.Contar(Nivel.Critico)} crítico(s), {relatorio.Contar(Nivel.Atencao)} atenção, {relatorio.Contar(Nivel.Indisponivel)} não verificado(s)");
            return relatorio;
        }

        // --- ARMAZENAMENTO E MEMÓRIA ---

        private IEnumerable<ItemDiagnostico> VerificarDiscos() => _hardware.LerDiscos().Select(AvaliarDisco);

        public static ItemDiagnostico AvaliarDisco(DiscoInfo disco)
        {
            const int saudavel = 0, alerta = 1, comDefeito = 2;
            string nome = $"{disco.Modelo} ({disco.Tamanho})";
            string setores = disco.SetoresRealocados is uint n ? (n == 1 ? "1 setor realocado" : $"{n} setores realocados") : "contador de setores não disponível";

            if (disco.SaudeWindows == comDefeito || disco.Status.Equals("Pred Fail", StringComparison.OrdinalIgnoreCase))
                return new(Armazenamento, nome, Nivel.Critico, $"Falha iminente, {setores}", "Fazer backup imediatamente e substituir o disco.");
            if (disco.SaudeWindows == alerta || disco.SetoresRealocados > 0)
                return new(Armazenamento, nome, Nivel.Atencao, $"Sinais de desgaste, {setores}", "Fazer backup e acompanhar: se o número subir, substituir o disco.");
            if (disco.SaudeWindows == saudavel || disco.Status.Equals("OK", StringComparison.OrdinalIgnoreCase))
                return new(Armazenamento, nome, Nivel.Ok, $"Sem alertas, {setores}");
            return new(Armazenamento, nome, Nivel.Indisponivel, "O disco não informa a saúde ao Windows");
        }

        private static IEnumerable<ItemDiagnostico> VerificarEspaco() =>
            DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => AvaliarEspaco(d.Name, d.TotalFreeSpace, d.TotalSize));

        public static ItemDiagnostico AvaliarEspaco(string unidade, long livre, long total)
        {
            double percentual = total > 0 ? livre * 100.0 / total : 0;
            var nivel = percentual < 10 ? Nivel.Critico : percentual < 20 ? Nivel.Atencao : Nivel.Ok;
            const double gb = 1024.0 * 1024 * 1024;
            return new(Armazenamento, $"Espaço livre em {unidade}", nivel, $"{livre / gb:N0} GB de {total / gb:N0} GB ({percentual:N0}%)",
                nivel == Nivel.Ok ? null : "Liberar espaço ou mover arquivos para outro disco.");
        }

        private static IEnumerable<ItemDiagnostico> VerificarMemoria()
        {
            var so = Consultar("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem").First();
            double totalGb = Convert.ToDouble(so["TotalVisibleMemorySize"]) / (1024 * 1024);
            double livreGb = Convert.ToDouble(so["FreePhysicalMemory"]) / (1024 * 1024);
            double uso = (totalGb - livreGb) * 100 / totalGb;

            // Um PC de 8 GB mostra cerca de 7,8 GB utilizáveis
            var nivel = totalGb < 7 || uso > 90 ? Nivel.Atencao : Nivel.Ok;
            yield return new(Memoria, "Memória RAM", nivel, $"{totalGb:N1} GB utilizáveis, {uso:N0}% em uso agora",
                nivel == Nivel.Ok ? null : "Fechar programas pesados e avaliar um aumento de memória.");
        }

        private IEnumerable<ItemDiagnostico> VerificarEventos(string nome, string provedor, string filtro, Nivel nivelSeHouver, string recomendacao)
        {
            int total = _eventos.Contar(provedor, filtro);
            yield return total == 0
                ? new(Estabilidade, nome, Nivel.Ok, $"Nenhum nos últimos {EventosService.Dias} dias")
                : new(Estabilidade, nome, nivelSeHouver, $"{EventosService.Formatar(total)} nos últimos {EventosService.Dias} dias", recomendacao);
        }

        // --- SEGURANÇA ---

        private static IEnumerable<ItemDiagnostico> VerificarAntivirus()
        {
            var produtos = Consultar("SELECT displayName, productState FROM AntiVirusProduct", @"root\SecurityCenter2")
                .Select(o => (Nome: o["displayName"]?.ToString() ?? "Antivírus", Estado: LerEstadoAntivirus(Convert.ToUInt32(o["productState"] ?? 0))))
                .ToList();
            yield return AvaliarAntivirus(produtos);
        }

        // productState: 0x1000 indica proteção ligada; 0x10 indica definições desatualizadas
        public static (bool Ativo, bool Atualizado) LerEstadoAntivirus(uint estado) => ((estado & 0x1000) != 0, (estado & 0x10) == 0);

        public static ItemDiagnostico AvaliarAntivirus(IReadOnlyList<(string Nome, (bool Ativo, bool Atualizado) Estado)> produtos)
        {
            var ativos = produtos.Where(p => p.Estado.Ativo).ToList();
            if (ativos.Count == 0)
                return new(Seguranca, "Antivírus", Nivel.Critico, "Nenhum antivírus ativo", "Ativar o Microsoft Defender ou instalar um antivírus.");

            string nomes = string.Join(", ", ativos.Select(p => p.Nome));
            return ativos.Any(p => p.Estado.Atualizado)
                ? new(Seguranca, "Antivírus", Nivel.Ok, $"{nomes}: ativo e atualizado")
                : new(Seguranca, "Antivírus", Nivel.Atencao, $"{nomes}: ativo, mas desatualizado", "Atualizar as definições do antivírus.");
        }

        private static IEnumerable<ItemDiagnostico> VerificarFirewall()
        {
            var desligados = Consultar("SELECT InstanceID, Enabled FROM MSFT_NetFirewallProfile", @"root\StandardCimv2")
                .Where(o => Convert.ToInt32(o["Enabled"] ?? 0) == 0)
                .Select(o => (o["InstanceID"]?.ToString() ?? "").Split('|').Last())
                .Select(p => p switch { "Domain" => "Domínio", "Private" => "Privado", "Public" => "Público", _ => p })
                .ToList();
            yield return desligados.Count == 0
                ? new(Seguranca, "Firewall do Windows", Nivel.Ok, "Ativo em todos os perfis")
                : new(Seguranca, "Firewall do Windows", Nivel.Atencao, $"Desligado em: {string.Join(", ", desligados)}", "Ativar o firewall, a menos que outro programa faça esse papel.");
        }

        private static IEnumerable<ItemDiagnostico> VerificarBitLocker()
        {
            var volumes = Consultar("SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume", @"root\CIMV2\Security\MicrosoftVolumeEncryption")
                .Where(o => o["DriveLetter"] != null)
                .Select(o => (Letra: o["DriveLetter"].ToString()!, Status: Convert.ToInt32(o["ProtectionStatus"] ?? 2)))
                .OrderBy(v => v.Letra)
                .ToList();
            var textos = volumes.Select(v => $"{v.Letra} {v.Status switch { 0 => "sem proteção", 1 => "protegido", _ => "bloqueado" }}");
            yield return new(Seguranca, "BitLocker", Nivel.Informativo, volumes.Count == 0 ? "Nenhum volume compatível" : string.Join(", ", textos),
                volumes.Any(v => v.Status != 0) ? "Guardar a chave de recuperação antes de formatar ou alterar a BIOS." : null);
        }

        private static IEnumerable<ItemDiagnostico> VerificarTpm()
        {
            var tpm = Consultar("SELECT SpecVersion, IsEnabled_InitialValue FROM Win32_Tpm", @"root\CIMV2\Security\MicrosoftTpm").FirstOrDefault();
            string valor = tpm == null
                ? "Não detectado"
                : $"Versão {tpm["SpecVersion"]?.ToString()?.Split(',')[0]}, {(tpm["IsEnabled_InitialValue"] is true ? "ativado" : "desativado")}";
            yield return new(Seguranca, "TPM", Nivel.Informativo, valor);
        }

        private static IEnumerable<ItemDiagnostico> VerificarSecureBoot()
        {
            using var chave = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            string valor = chave?.GetValue("UEFISecureBootEnabled") switch { 1 => "Ativada", 0 => "Desativada", _ => "Não suportada (BIOS legado)" };
            yield return new(Seguranca, "Inicialização segura", Nivel.Informativo, valor);
        }

        // --- SISTEMA ---

        private static IEnumerable<ItemDiagnostico> VerificarLicenca()
        {
            const string idWindows = "55c92734-d682-4d71-983e-d6ec3f16059f";
            const int licenciado = 1;
            bool ativado = Consultar($"SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='{idWindows}' AND PartialProductKey IS NOT NULL")
                .Any(o => Convert.ToInt32(o["LicenseStatus"] ?? 0) == licenciado);
            yield return ativado
                ? new(Sistema, "Ativação do Windows", Nivel.Ok, "Ativado")
                : new(Sistema, "Ativação do Windows", Nivel.Atencao, "Não ativado", "Ativar com uma licença válida.");
        }

        private static IEnumerable<ItemDiagnostico> VerificarAtualizacoes()
        {
            // O WMI devolve a data sempre no formato americano
            var datas = Consultar("SELECT InstalledOn FROM Win32_QuickFixEngineering")
                .Select(o => DateTime.TryParse(o["InstalledOn"]?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null)
                .Where(d => d != null)
                .ToList();
            if (datas.Count == 0)
            {
                yield return new(Sistema, "Atualizações do Windows", Nivel.Indisponivel, "Data da última atualização não informada");
                yield break;
            }

            var ultima = datas.Max()!.Value;
            int dias = (DateTime.Today - ultima.Date).Days;
            yield return dias > 60
                ? new(Sistema, "Atualizações do Windows", Nivel.Atencao, $"Última em {ultima:dd/MM/yyyy} ({dias} dias)", "Executar o Windows Update.")
                : new(Sistema, "Atualizações do Windows", Nivel.Ok, $"Última em {ultima:dd/MM/yyyy}");
        }

        private static IEnumerable<ItemDiagnostico> VerificarReinicioPendente()
        {
            string[] chaves =
            [
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"
            ];
            bool pendente = chaves.Any(c => { using var chave = Registry.LocalMachine.OpenSubKey(c); return chave != null; });
            yield return pendente
                ? new(Sistema, "Reinicialização pendente", Nivel.Atencao, "Sim", "Reiniciar para concluir as atualizações.")
                : new(Sistema, "Reinicialização pendente", Nivel.Ok, "Não");
        }

        private static IEnumerable<ItemDiagnostico> VerificarTempoLigado()
        {
            int dias = (int)TimeSpan.FromMilliseconds(Environment.TickCount64).TotalDays;
            string valor = dias switch { 0 => "Menos de 1 dia", 1 => "1 dia", _ => $"{dias} dias" };
            yield return dias > 14
                ? new(Sistema, "Tempo ligado", Nivel.Atencao, valor, "Reiniciar o computador.")
                : new(Sistema, "Tempo ligado", Nivel.Ok, valor);
        }

        private static IEnumerable<ItemDiagnostico> VerificarDispositivos()
        {
            const int desativadoPeloUsuario = 22, semDriver = 28, desconectado = 45;
            var problemas = Consultar("SELECT Name, DeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")
                .Select(o => (Nome: o["Name"]?.ToString() ?? o["DeviceID"]?.ToString() ?? "Desconhecido", Codigo: Convert.ToInt32(o["ConfigManagerErrorCode"])))
                .Where(d => d.Codigo is not (desativadoPeloUsuario or desconectado))
                .ToList();
            if (problemas.Count == 0)
            {
                yield return new(Sistema, "Dispositivos com problema", Nivel.Ok, "Nenhum");
                yield break;
            }

            foreach (var (nome, codigo) in problemas)
                yield return new(Sistema, nome, Nivel.Atencao, codigo == semDriver ? "Driver não instalado" : $"Com erro (código {codigo})",
                    codigo == semDriver ? "Instalar o driver do fabricante da placa-mãe ou do notebook." : "Reconectar o dispositivo ou reinstalar o driver.");
        }

        private static IEnumerable<ItemDiagnostico> VerificarInicializacao()
        {
            // Ignora as contas internas do Windows, que repetem os mesmos programas
            string[] contasInternas = [@"HKU\S-1-5-18\", @"HKU\S-1-5-19\", @"HKU\S-1-5-20\", @"HKU\.DEFAULT\"];
            var programas = Consultar("SELECT Name, Location FROM Win32_StartupCommand")
                .Where(o => !contasInternas.Any(c => (o["Location"]?.ToString() ?? "").StartsWith(c, StringComparison.OrdinalIgnoreCase)))
                .Select(o => o["Name"]?.ToString() ?? "")
                .Where(n => n.Length > 0)
                .Distinct()
                .Order()
                .ToList();
            yield return new(Sistema, "Programas na inicialização", Nivel.Informativo,
                programas.Count == 0 ? "Nenhum" : $"{programas.Count}: {string.Join(", ", programas)}",
                programas.Count > 10 ? "Desativar os desnecessários no Gerenciador de Tarefas. A lista inclui os que já estão desativados." : null);
        }

        // --- REDE E BATERIA ---

        private static IEnumerable<ItemDiagnostico> VerificarRede()
        {
            bool internet = Responde(IPAddress.Parse("8.8.8.8")) || Responde(IPAddress.Parse("1.1.1.1"));
            var gateway = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses)
                .Select(g => g.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));

            if (gateway == null)
                yield return new(Rede, "Roteador", Nivel.Atencao, "Nenhum gateway configurado", "Verificar cabo, Wi-Fi e DHCP.");
            else if (Responde(gateway))
                yield return new(Rede, "Roteador", Nivel.Ok, $"{gateway} responde");
            else if (internet)
                yield return new(Rede, "Roteador", Nivel.Informativo, $"{gateway} não responde a ping, mas há internet");
            else
                yield return new(Rede, "Roteador", Nivel.Atencao, $"{gateway} não responde", "Verificar cabo, Wi-Fi e roteador.");

            yield return internet
                ? new(Rede, "Internet", Nivel.Ok, "Conectada")
                : new(Rede, "Internet", Nivel.Atencao, "Sem resposta a ping", "Verificar roteador e provedor. Algumas redes corporativas bloqueiam ping.");

            bool dns;
            try { dns = Dns.GetHostAddressesAsync("www.microsoft.com").Wait(5000); }
            catch (AggregateException) { dns = false; }
            yield return dns
                ? new(Rede, "DNS", Nivel.Ok, "Resolvendo nomes")
                : new(Rede, "DNS", Nivel.Atencao, "Não resolve nomes", "Limpar o cache DNS ou trocar o servidor DNS.");
        }

        private static bool Responde(IPAddress endereco)
        {
            using var ping = new Ping();
            for (int tentativa = 0; tentativa < 2; tentativa++)
            {
                try { if (ping.Send(endereco, 2000).Status == IPStatus.Success) return true; }
                catch (PingException) { return false; }
            }
            return false;
        }

        private static IEnumerable<ItemDiagnostico> VerificarBateria()
        {
            // Computador de mesa: não há o que avaliar
            if (!Consultar("SELECT DeviceID FROM Win32_Battery").Any()) yield break;

            double original = Consultar("SELECT DesignedCapacity FROM BatteryStaticData", @"root\WMI").Sum(o => Convert.ToDouble(o["DesignedCapacity"] ?? 0));
            double atual = Consultar("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", @"root\WMI").Sum(o => Convert.ToDouble(o["FullChargedCapacity"] ?? 0));
            yield return AvaliarBateria(original, atual);
        }

        public static ItemDiagnostico AvaliarBateria(double original, double atual)
        {
            if (original <= 0 || atual <= 0)
                return new(Bateria, "Saúde da bateria", Nivel.Indisponivel, "A bateria não informa a capacidade");
            double saude = Math.Min(100, atual * 100 / original);
            var nivel = saude < 50 ? Nivel.Critico : saude < 80 ? Nivel.Atencao : Nivel.Ok;
            return new(Bateria, "Saúde da bateria", nivel, $"{saude:N0}% da capacidade original", nivel == Nivel.Ok ? null : "Avaliar a troca da bateria.");
        }

        // --- APOIO ---

        private (string Modelo, string Serie) LerIdentificacao()
        {
            try
            {
                var pc = Consultar("SELECT Manufacturer, Model FROM Win32_ComputerSystem").FirstOrDefault();
                var bios = Consultar("SELECT SerialNumber FROM Win32_BIOS").FirstOrDefault();
                return (Limpar($"{pc?["Manufacturer"]} {pc?["Model"]}"), Limpar(bios?["SerialNumber"]?.ToString()));
            }
            catch (ManagementException ex)
            {
                _runner.Registrar($"FALHA   Identificação do computador: {ex.Message}");
                return ("Não informado", "Não informado");
            }
        }

        // PCs montados trazem textos de fábrica no lugar dos dados reais
        private static string Limpar(string? valor) =>
            string.IsNullOrWhiteSpace(valor) || valor.Contains("O.E.M.", StringComparison.OrdinalIgnoreCase)
            || valor.Contains("System manufacturer", StringComparison.OrdinalIgnoreCase) || valor.Contains("Default string", StringComparison.OrdinalIgnoreCase)
                ? "Não informado" : valor.Trim();

        private static List<ManagementObject> Consultar(string consulta, string escopo = @"root\cimv2")
        {
            var opcoes = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(30) };
            using var searcher = new ManagementObjectSearcher(new ManagementScope(escopo), new ObjectQuery(consulta), opcoes);
            return searcher.Get().Cast<ManagementObject>().ToList();
        }
    }
}
