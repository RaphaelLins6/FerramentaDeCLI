using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;

namespace ToolManutencao.Services
{
    public class RedeService
    {
        private readonly ProcessRunner _runner;

        public RedeService(ProcessRunner runner) => _runner = runner;

        public static IPAddress? ObterGateway() =>
            NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses)
                .Select(g => g.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));

        /// <returns>Nulo se a porta aceitou a conexão; caso contrário, o motivo da falha.</returns>
        public string? TestarPorta(string host, int porta)
        {
            string? falha = null;
            try
            {
                using var cliente = new TcpClient();
                using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                cliente.ConnectAsync(host, porta, limite.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) { falha = "sem resposta em 5 segundos (porta bloqueada ou computador desligado)"; }
            catch (SocketException ex)
            {
                falha = ex.SocketErrorCode switch
                {
                    SocketError.ConnectionRefused => "conexão recusada (porta fechada)",
                    SocketError.HostNotFound or SocketError.NoData => "endereço não encontrado",
                    _ => ex.Message
                };
            }
            _runner.Registrar($"{(falha == null ? "OK    " : "FALHA ")}  Porta {host}:{porta}{(falha == null ? " aberta" : $": {falha}")}");
            return falha;
        }

        /// <summary>Endereços guardados no cache DNS do Windows. O log recebe só a quantidade, para não expor o que o cliente acessou.</summary>
        [SupportedOSPlatform("windows")]
        public List<(string Endereco, TimeSpan Expira)> LerCacheDns()
        {
            var registros = Wmi.Consultar("SELECT Entry, TimeToLive FROM MSFT_DNSClientCache", @"root\StandardCimv2")
                .Select(o => (o["Entry"]?.ToString() ?? "", Convert.ToInt64(o["TimeToLive"] ?? 0)));
            var enderecos = AgruparCacheDns(registros);
            _runner.Registrar($"OK      Cache DNS consultado: {enderecos.Count} endereço(s)");
            return enderecos;
        }

        // O cache tem uma linha por resposta (IPv4, IPv6, apelidos); aqui cada endereço aparece uma vez
        public static List<(string Endereco, TimeSpan Expira)> AgruparCacheDns(IEnumerable<(string Nome, long Segundos)> registros) =>
            registros
                .Select(r => (Nome: r.Nome.Trim().TrimEnd('.').ToLowerInvariant(), r.Segundos))
                // Consultas reversas (IP para nome) não são endereços pesquisados
                .Where(r => r.Nome.Length > 0 && !r.Nome.EndsWith(".arpa", StringComparison.Ordinal))
                .GroupBy(r => r.Nome)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (g.Key, TimeSpan.FromSeconds(g.Max(r => r.Segundos))))
                .ToList();

        public ResultadoProcesso RenovarIp()
        {
            // O /release falha quando há adaptadores desconectados; o que importa é o /renew
            _runner.Executar("ipconfig.exe", ["/release"]);
            return _runner.Executar("ipconfig.exe", ["/renew"]);
        }

        public List<(string Etapa, ResultadoProcesso Resultado)> Redefinir()
        {
            // Guarda no log a configuração atual, para refazer um IP fixo se for preciso
            _runner.Executar("ipconfig.exe", ["/all"]);
            return
            [
                ("Winsock", _runner.Executar("netsh.exe", ["winsock", "reset"])),
                ("TCP/IP", _runner.Executar("netsh.exe", ["int", "ip", "reset"])),
                ("Cache DNS", _runner.Executar("ipconfig.exe", ["/flushdns"]))
            ];
        }
    }
}
