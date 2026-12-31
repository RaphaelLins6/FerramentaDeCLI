using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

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
