using System.Management;

namespace ToolManutencao.Services
{
    public enum SituacaoPonto { Criado, JaExisteRecente, Falhou }

    public class PontoRestauracaoService
    {
        private const string Escopo = @"root\default";

        private readonly ProcessRunner _runner;

        public PontoRestauracaoService(ProcessRunner runner) => _runner = runner;

        public (SituacaoPonto Situacao, string Mensagem) Criar(string descricao)
        {
            var resultado = CriarSemLog(descricao);
            _runner.Registrar($"{(resultado.Situacao == SituacaoPonto.Falhou ? "FALHA " : "OK    ")}  Ponto de restauração: {resultado.Mensagem}");
            return resultado;
        }

        public static (uint Numero, DateTime Data)? LerUltimo() =>
            Wmi.Consultar("SELECT SequenceNumber, CreationTime FROM SystemRestore", Escopo)
                .Select(o => ((uint Numero, DateTime Data)?)(Convert.ToUInt32(o["SequenceNumber"]), LerData(o["CreationTime"]?.ToString())))
                .OrderByDescending(p => p!.Value.Numero)
                .FirstOrDefault();

        private static (SituacaoPonto Situacao, string Mensagem) CriarSemLog(string descricao)
        {
            const uint alteracaoDeConfiguracao = 12, inicioDeAlteracao = 100, servicoDesativado = 1058;
            try
            {
                var anterior = LerUltimo();
                using var classe = new ManagementClass($@"{Escopo}:SystemRestore");
                using var parametros = classe.GetMethodParameters("CreateRestorePoint");
                parametros["Description"] = descricao;
                parametros["RestorePointType"] = alteracaoDeConfiguracao;
                parametros["EventType"] = inicioDeAlteracao;
                using var retorno = classe.InvokeMethod("CreateRestorePoint", parametros, null);
                uint codigo = Convert.ToUInt32(retorno["ReturnValue"]);

                if (codigo == servicoDesativado)
                    return (SituacaoPonto.Falhou, "a Proteção do Sistema está desativada neste computador");
                if (codigo != 0)
                    return (SituacaoPonto.Falhou, $"o Windows recusou o pedido (código {codigo})");

                // O Windows devolve sucesso mesmo quando ignora o pedido, então é preciso conferir
                var ultimo = LerUltimo();
                if (ultimo != null && ultimo.Value.Numero != anterior?.Numero)
                    return (SituacaoPonto.Criado, "ponto criado");
                if (ultimo != null && DateTime.Now - ultimo.Value.Data < TimeSpan.FromHours(24))
                    return (SituacaoPonto.JaExisteRecente, $"o Windows cria um por dia; continua valendo o de {ultimo.Value.Data:dd/MM/yyyy HH:mm}");
                return (SituacaoPonto.Falhou, "o Windows não criou o ponto; confira a Proteção do Sistema");
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                return (SituacaoPonto.Falhou, ex.Message);
            }
        }

        // O campo vem em UTC no formato do WMI (aaaaMMddHHmmss...)
        public static DateTime LerData(string? valor) =>
            valor?.Length >= 14 && DateTime.TryParseExact(valor[..14], "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var data) ? data : DateTime.MinValue;
    }
}
