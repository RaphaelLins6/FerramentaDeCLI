using ToolManutencao;
using ToolManutencao.Commands;
using ToolManutencao.Commands.Cli;

var servicos = new Servicos();

// Com argumentos, executa um comando e sai; sem argumentos, abre o menu
if (args.Length > 0) return Aplicativo.Executar(args, servicos);

new MenuPrincipal(servicos).Executar();
return 0;
