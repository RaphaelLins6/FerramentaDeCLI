using System.Text;
using ToolManutencao.Models;

namespace ToolManutencao.Services
{
    public enum SituacaoInstalacao { Instalado, JaInstalado, Falhou }

    public class WingetService
    {
        // Códigos do winget que indicam que o programa já está instalado e atualizado
        private const int SemAtualizacao = unchecked((int)0x8A15002B);
        private const int JaInstalado = unchecked((int)0x8A150061);

        private readonly ProcessRunner _runner;

        public WingetService(ProcessRunner runner) => _runner = runner;

        public (SituacaoInstalacao Situacao, string Motivo) Instalar(Programa programa)
        {
            var resultado = _runner.Executar("winget",
                ["install", "--id", programa.Id, "--exact", "--source", "winget", "--silent", "--disable-interactivity",
                 "--accept-package-agreements", "--accept-source-agreements"],
                TimeSpan.FromMinutes(60), Encoding.UTF8);

            if (resultado.Sucesso) return (SituacaoInstalacao.Instalado, "");
            return resultado.CodigoSaida is SemAtualizacao or JaInstalado
                ? (SituacaoInstalacao.JaInstalado, "")
                : (SituacaoInstalacao.Falhou, resultado.Motivo);
        }

        public ResultadoProcesso ListarAtualizacoes() =>
            _runner.ExecutarInterativo("winget", "upgrade", "--source", "winget", "--accept-source-agreements", "--disable-interactivity");

        public ResultadoProcesso AtualizarTudo() =>
            _runner.ExecutarInterativo("winget", "upgrade", "--all", "--source", "winget", "--silent", "--disable-interactivity",
                "--accept-package-agreements", "--accept-source-agreements");
    }
}
