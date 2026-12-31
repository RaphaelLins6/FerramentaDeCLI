using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ToolManutencao.Services
{
    public record ResultadoProcesso(int? CodigoSaida, string Saida, string Erro, string? Falha = null)
    {
        /// <summary>Alguns programas usam códigos diferentes de zero para indicar sucesso.</summary>
        public bool CodigoAceito { get; init; }

        public bool Sucesso => Falha == null && (CodigoSaida == 0 || CodigoAceito);

        // Texto curto para exibir ao usuário quando algo dá errado
        public string Motivo => Falha ?? $"código de saída {CodigoSaida}";
    }

    /// <summary>Ponto único de execução de comandos externos, com log e tempo limite.</summary>
    public class ProcessRunner
    {
        private static readonly TimeSpan TempoLimitePadrao = TimeSpan.FromMinutes(5);

        // Ferramentas de console do Windows escrevem na página de código OEM (850 em português)
        private static readonly Encoding CodificacaoPadrao = ObterCodificacaoPadrao();

        private readonly LogService _log;

        public ProcessRunner(LogService log) => _log = log;

        public string CaminhoLog => _log.CaminhoArquivo;

        public void Registrar(string mensagem) => _log.Registrar(mensagem);

        /// <summary>Executa sem mostrar nada na tela e captura a saída.</summary>
        public ResultadoProcesso Executar(string arquivo, string[] argumentos, TimeSpan? tempoLimite = null, Encoding? codificacao = null, Func<int, bool>? aceitar = null)
        {
            var limite = tempoLimite ?? TempoLimitePadrao;
            var psi = CriarInfo(arquivo, argumentos);
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = codificacao ?? CodificacaoPadrao;
            psi.StandardErrorEncoding = codificacao ?? CodificacaoPadrao;

            return ExecutarComLog(psi, processo =>
            {
                // As duas saídas são lidas em paralelo: se o buffer encher, o processo trava
                var saida = processo.StandardOutput.ReadToEndAsync();
                var erro = processo.StandardError.ReadToEndAsync();

                if (!processo.WaitForExit((int)limite.TotalMilliseconds))
                {
                    processo.Kill(entireProcessTree: true);
                    return new ResultadoProcesso(null, "", "", $"tempo limite de {limite} excedido");
                }

                return new ResultadoProcesso(processo.ExitCode, saida.GetAwaiter().GetResult().Trim(), erro.GetAwaiter().GetResult().Trim())
                {
                    CodigoAceito = aceitar?.Invoke(processo.ExitCode) ?? false
                };
            });
        }

        /// <summary>Executa mostrando a saída direto no console. O log guarda só o código de saída.</summary>
        public ResultadoProcesso ExecutarInterativo(string arquivo, params string[] argumentos) =>
            ExecutarComLog(CriarInfo(arquivo, argumentos), processo =>
            {
                processo.WaitForExit();
                return new ResultadoProcesso(processo.ExitCode, "", "");
            });

        private static Encoding ObterCodificacaoPadrao()
        {
            if (!OperatingSystem.IsWindows()) return Encoding.UTF8;
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }

        private static ProcessStartInfo CriarInfo(string arquivo, string[] argumentos)
        {
            var psi = new ProcessStartInfo { FileName = arquivo, UseShellExecute = false };
            foreach (var argumento in argumentos) psi.ArgumentList.Add(argumento);
            return psi;
        }

        private ResultadoProcesso ExecutarComLog(ProcessStartInfo psi, Func<Process, ResultadoProcesso> executar)
        {
            string comando = $"{psi.FileName} {string.Join(' ', psi.ArgumentList)}";
            _log.Registrar($"INÍCIO  {comando}");
            var cronometro = Stopwatch.StartNew();

            ResultadoProcesso resultado;
            try
            {
                using var processo = Process.Start(psi) ?? throw new InvalidOperationException("o processo não foi iniciado");
                resultado = executar(processo);
            }
            catch (Exception ex)
            {
                resultado = new ResultadoProcesso(null, "", "", ex.Message);
            }

            var texto = new StringBuilder($"{(resultado.Sucesso ? "OK    " : "FALHA ")}  {comando} ({resultado.Motivo}, {cronometro.Elapsed.TotalSeconds:0.0}s)");
            if (resultado.Saida.Length > 0) texto.AppendLine().Append(resultado.Saida);
            if (resultado.Erro.Length > 0) texto.AppendLine().Append("[stderr] ").Append(resultado.Erro);
            _log.Registrar(texto.ToString());

            return resultado;
        }
    }
}
