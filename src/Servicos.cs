using ToolManutencao.Services;

namespace ToolManutencao
{
    /// <summary>Monta os serviços uma única vez, para o menu e o modo por comando usarem os mesmos.</summary>
    public class Servicos
    {
        public Servicos(LogService? log = null)
        {
            Runner = new ProcessRunner(log ?? new LogService());
            Eventos = new EventosService(Runner);
            Hardware = new HardwareService(Runner);
            Diagnostico = new DiagnosticoService(Hardware, Eventos, Runner);
            Winget = new WingetService(Runner);
            Manutencao = new ManutencaoService(Runner);
            Pontos = new PontoRestauracaoService(Runner);
            Rede = new RedeService(Runner);
            Impressoras = new ImpressoraService(Runner);
            Backup = new BackupService(Runner);
        }

        public ProcessRunner Runner { get; }
        public EventosService Eventos { get; }
        public HardwareService Hardware { get; }
        public DiagnosticoService Diagnostico { get; }
        public WingetService Winget { get; }
        public ManutencaoService Manutencao { get; }
        public PontoRestauracaoService Pontos { get; }
        public RedeService Rede { get; }
        public ImpressoraService Impressoras { get; }
        public BackupService Backup { get; }
        public LimpezaService Limpeza { get; } = new();
        public CatalogoService Catalogo { get; init; } = new();
        public RelatorioHtmlService Relatorios { get; init; } = new();
    }
}
