# Arquitetura

Como a ferramenta é organizada, o que cada serviço faz e por que foi feita assim. Para instalar e usar, veja o [README](../README.md). Para o que está pronto e o que falta, veja a [situação do projeto](SITUACAO.md).

- [Visão geral](#visão-geral)
- [Como roda](#como-roda)
- [Camadas](#camadas)
- [Serviços](#serviços)
- [Diagnóstico completo](#diagnóstico-completo)
- [Menus e comandos](#menus-e-comandos)
- [O que altera o computador](#o-que-altera-o-computador)
- [Arquivos gerados](#arquivos-gerados)
- [Decisões e motivos](#decisões-e-motivos)
- [Linux](#linux)
- [Compilação e publicação](#compilação-e-publicação)
- [Como adicionar uma função](#como-adicionar-uma-função)

## Visão geral

É um aplicativo de console em C# e .NET 10, em um único projeto. Ele não tem servidor, banco de dados nem conta: roda no computador atendido e usa o que o Windows já oferece, por três caminhos:

- **WMI e registro**, para ler hardware, segurança e configurações;
- **programas do próprio Windows** (`dism`, `sfc`, `robocopy`, `netsh`, `winget` e outros), para executar ações;
- **bibliotecas do .NET**, para arquivos, ping, DNS e teste de porta.

```mermaid
flowchart TD
    P[Program.cs] -->|sem argumentos| M[MenuPrincipal]
    P -->|com argumentos| A[Cli/Aplicativo]
    M --> T[Telas em Commands]
    A --> C[Cli/Comandos]
    C --> T
    T --> S[Serviços em Services]
    S --> R[ProcessRunner]
    S --> W[WMI e registro]
    S --> N[Arquivos e rede do .NET]
    R --> X[Programas do Windows]
    R --> L[LogService]
```

Três bibliotecas são usadas:

| Pacote | Versão | Para quê |
|---|---|---|
| Spectre.Console | 0.49.1 | Menus, tabelas, cores e perguntas |
| Spectre.Console.Cli | 0.49.1 | Modo por comando, opções e ajuda |
| System.Management | 8.0.0 | Consultas WMI |

## Como roda

1. No Windows, o `app.manifest` exige administrador, e o sistema pede a permissão ao abrir.
2. O `Program.cs` cria um objeto `Servicos`, que monta todos os serviços uma vez e entrega a eles o mesmo `ProcessRunner`.
3. Sem argumentos, abre o `MenuPrincipal`, que fica em laço até **Sair**.
4. Com argumentos, o `Aplicativo` identifica o comando, executa e devolve um código de saída.
5. Nos dois casos, a ação passa pelas mesmas classes de tela e pelos mesmos serviços.

## Camadas

| Pasta | Responsabilidade | Não deve |
|---|---|---|
| `src/Commands` | Mostrar menus, tabelas e avisos; pedir confirmação | Ter regra de negócio |
| `src/Commands/Cli` | Traduzir argumentos em chamadas às telas e definir o código de saída | Repetir o que a tela já faz |
| `src/Services` | Ler dados, executar ações e avaliar resultados | Escrever na tela ou perguntar algo |
| `src/Models` | Guardar os dados trocados entre as camadas | Ter dependências externas |

A classe `Tela` reúne o que todos os menus usam: título, escolha, confirmação em `s`/`n`, espera e exibição de resultado. O `Tela.Menu` também captura erros inesperados, grava no log e volta ao menu.

Há uma exceção à separação: no `ExecutarInterativo`, o programa do Windows escreve direto no console. Isso vale para ping, rota, `winget upgrade` e janelas como a Limpeza de Disco.

## Serviços

### Base

| Serviço | O que faz | Por quê |
|---|---|---|
| `ProcessRunner` | Executa programas externos, mede o tempo, aplica limite (5 minutos por padrão) e grava tudo no log | Um ponto único dá registro e limite de tempo às ações. Ficam de fora só a abertura do relatório e a busca da GPU no Linux |
| `LogService` | Grava um arquivo de log por dia | Permite saber o que foi feito em cada máquina |
| `Wmi` | Faz consultas WMI com limite de 30 segundos | Um WMI com problema não deve travar a ferramenta. O `HardwareService` ainda faz a maior parte das consultas sem esse limite |
| `EventosService` | Conta eventos do log Sistema nos últimos 30 dias, até 100 | Mostra instabilidade sem ler o log inteiro |
| `SmartParser` | Extrai um valor do bloco bruto S.M.A.R.T. | O Windows entrega só os bytes; o atributo 5 são os setores realocados |

O `ProcessRunner` tem dois modos. O `Executar` captura a saída, e é usado quando a ferramenta precisa interpretar o resultado. O `ExecutarInterativo` mostra a saída ao vivo, não tem limite de tempo e registra só o código de saída.

### Funções

| Serviço | O que faz | Como |
|---|---|---|
| `HardwareService` | SO, processador, RAM, discos e GPU | WMI; a memória da GPU vem do registro, porque o campo do WMI para em 4 GB |
| `DiagnosticoService` | Faz as 20 verificações e classifica cada uma | WMI, registro, eventos, ping e DNS |
| `RelatorioHtmlService` | Gera o relatório | Um HTML único, sem internet nem arquivos extras |
| `CatalogoService` | Lê e valida o `perfis.json` | Usa o arquivo ao lado do executável ou, sem ele, a cópia embutida |
| `WingetService` | Instala e atualiza programas | `winget`, em modo silencioso e pelo ID exato |
| `RedeService` | Gateway, teste de porta, cache DNS, renovação de IP e redefinição | .NET, WMI, `ipconfig` e `netsh` |
| `ManutencaoService` | Reparo, licença e plano de energia | `dism`, `sfc`, `slmgr` e `powercfg` |
| `LimpezaService` | Calcula e apaga temporários | .NET, em `%TEMP%` e `C:\Windows\Temp` |
| `PontoRestauracaoService` | Cria o ponto e confere se ele existe | WMI, classe `SystemRestore` |
| `BackupService` | Copia pastas do usuário, drivers e redes Wi-Fi | `robocopy`, `pnputil` e `netsh` |
| `ImpressoraService` | Lista impressoras, limpa a fila e reinicia o serviço | WMI e `net stop`/`net start` |

## Diagnóstico completo

É somente leitura. Cada verificação roda isolada: se uma falhar, aparece como **Não verificado**, o erro vai para o log e as outras continuam.

| Categoria | Verificação | Atenção | Crítico |
|---|---|---|---|
| Armazenamento | Saúde dos discos | Alerta do Windows, setor realocado, 70 °C em SSD/NVMe ou 55 °C nos demais | Falha iminente |
| Armazenamento | Espaço livre | Menos de 20% | Menos de 10% |
| Memória | RAM | Menos de 7 GB utilizáveis ou uso acima de 90% | |
| Estabilidade | Telas azuis | | Qualquer uma em 30 dias |
| Estabilidade | Desligamentos inesperados | Qualquer um em 30 dias | |
| Estabilidade | Erros de hardware (WHEA) | Qualquer um em 30 dias | |
| Estabilidade | Erros de disco | Qualquer um em 30 dias | |
| Segurança | Antivírus | Desatualizado | Nenhum ativo |
| Segurança | Firewall | Desligado em algum perfil | |
| Segurança | BitLocker | Só informa | |
| Segurança | TPM | Só informa | |
| Segurança | Inicialização segura | Só informa | |
| Sistema | Ativação do Windows | Não ativado | |
| Sistema | Atualizações | Última há mais de 60 dias | |
| Sistema | Reinicialização pendente | Sim | |
| Sistema | Tempo ligado | Mais de 14 dias | |
| Sistema | Dispositivos | Com erro ou sem driver | |
| Sistema | Programas na inicialização | Só informa | |
| Rede | Roteador, internet e DNS | Sem resposta | |
| Bateria | Capacidade em relação à original | Abaixo de 80% | Abaixo de 50% |

A bateria só aparece em computadores que têm uma. No comando `diagnostico`, qualquer item crítico faz o código de saída ser `2`.

## Menus e comandos

| Menu no Windows | Opções | Comando equivalente |
|---|---|---|
| Diagnóstico Completo | Diagnóstico e relatório | `diagnostico` |
| Informações e Testes de Hardware | Informações, saúde dos discos, saúde da RAM | `hardware` (só informações) |
| Ferramentas de Rede | Ping, rota, roteador, porta, DNS, ver e limpar cache DNS, interfaces, renovar IP, redefinir | `cache-dns` (só ver o cache) |
| Instalar e Atualizar Programas | Por perfil, por escolha, atualizar tudo | `perfis`, `instalar`, `atualizar` |
| Manutenção do Sistema | Limpeza, reparo, ponto de restauração, Desempenho Máximo, licença | `limpar`, `ponto-restauracao` |
| Impressoras | Listar, limpar fila, reiniciar serviço | Nenhum |
| Backup e Restauração | Arquivos, drivers, Wi-Fi; restaurar drivers e Wi-Fi | `backup-drivers` |

Os comandos não fazem perguntas, para servir em scripts. Por isso, `limpar`, `instalar` e `atualizar` agem direto.

| Código de saída | Significado |
|---|---|
| `0` | Sucesso |
| `1` | Falha, argumento inválido ou erro inesperado |
| `2` | Diagnóstico com ao menos um problema crítico |

O `limpar` devolve `0` mesmo quando alguns arquivos estão em uso. A quantidade ignorada aparece na tela e no log. Uma opção desconhecida depois do comando é ignorada sem aviso: `limpar --simulr`, com erro de digitação, limpa de verdade.

## O que altera o computador

| Ação | Efeito | Proteção no menu |
|---|---|---|
| Limpeza de temporários | Apaga arquivos | Prévia, confirmação e preservação das últimas 24 horas |
| Reparo do Windows | Repara arquivos do sistema | Oferece ponto de restauração |
| Redefinir a rede | Perde IP e DNS fixos | Confirmação, ponto de restauração e configuração atual no log |
| Renovar IP | Derruba a conexão por alguns segundos | Confirmação |
| Restaurar drivers | Instala drivers | Confirmação e ponto de restauração |
| Limpar fila de impressão | Cancela todos os documentos | Confirmação |
| Instalar e atualizar programas | Instala e pode fechar programas abertos | Confirmação |
| Desempenho Máximo | Troca o plano de energia | Nenhuma; pode ser desfeito nas opções de energia |
| Limpar cache DNS, reiniciar spooler, restaurar Wi-Fi | Efeito pequeno | Nenhuma |

O backup nunca apaga nada na origem nem no destino.

## Arquivos gerados

| O quê | Onde | Cuidado |
|---|---|---|
| Log | `C:\ProgramData\FerramentaDeManutencao\Logs\AAAA-MM-DD.log` | Guarda a saída dos comandos, inclusive a configuração de rede. Não é apagado sozinho |
| Relatório | `Documentos\Relatorios de TI`, ou a pasta de `--saida` | Tem nome do cliente e número de série |
| Backup | Pasta escolhida, em `Backup_<conteúdo>_<computador>_<data>` | No Wi-Fi, as senhas ficam legíveis nos `.xml` |

Se o Windows pedir a senha de outra conta para liberar a permissão, `Documentos` e `%TEMP%` são os da conta que autorizou, não os do cliente. Nesse caso, use `--saida` para escolher a pasta do relatório.

## Decisões e motivos

| Decisão | Motivo |
|---|---|
| Aplicativo de console, sem instalador | Roda de um pen drive em qualquer atendimento |
| Executável com o .NET incluído | Funciona em um PC recém-formatado; o custo é o tamanho, perto de 75 MB |
| Menu e comandos sobre as mesmas telas | Uma correção vale para os dois modos |
| Sem contêiner de injeção de dependência | São poucos serviços, e a classe `Servicos` mostra a montagem inteira |
| Argumentos em lista, sem montar texto para o shell | Caminhos com espaço funcionam e não há injeção de comando |
| ID do programa validado no `perfis.json` | O ID vira argumento do `winget` e não pode virar outra opção |
| Consultas por WMI sempre que possível | O texto dos programas muda com o idioma do Windows; os campos do WMI não |
| Ausência de leitura diferente de zero | Um disco que não informa setores realocados não pode aparecer como saudável nesse item |
| DISM antes do SFC | O SFC usa como fonte a imagem que o DISM repara |
| Conferir o ponto de restauração depois de criar | O Windows devolve sucesso mesmo quando ignora o pedido |
| Ler o local real das pastas do usuário | O OneDrive move Área de Trabalho e Documentos |
| Códigos do `robocopy` abaixo de 8 como sucesso | É assim que ele indica cópia sem falhas |
| Cache DNS: log só com a quantidade | Não registrar o que o cliente acessou |
| Abrir o relatório pelo Explorer | O navegador não herda a permissão de administrador |
| Status da licença em vez de ativador | A ferramenta só informa se o Windows está ativado |

## Linux

O suporte é parcial. O menu tem três opções: informações do hardware, rede (sem renovar IP nem redefinir) e limpeza do cache do APT. No modo por comando, só `hardware`, a ajuda e a versão funcionam; os outros avisam que são do Windows e devolvem `1`.

A rede usa `ping`, `traceroute`, `nslookup`, `ip` e `resolvectl`, que precisam estar instalados. O log fica em `~/.local/share/FerramentaDeManutencao/Logs`.

## Compilação e publicação

Os comandos de compilação estão no [README](../README.md#-como-compilar-e-rodar). O projeto usa o alvo `net10.0-windows`, que também gera o executável do Linux.

```mermaid
flowchart LR
    T[Tag v1.2.3] --> G[GitHub Actions no Windows]
    G --> E[Executável único win-x64]
    E --> Z[Zip com o perfis.json]
    Z --> R[GitHub Releases]
```

O número da tag vira a versão do executável. O `perfis.json` sai fora do executável para poder ser editado. O fluxo só roda ao enviar uma tag: não há compilação automática em pull requests.

## Como adicionar uma função

1. Coloque a lógica em um serviço de `src/Services`, sem escrever na tela. Se ele chamar um programa, use o `ProcessRunner`.
2. Se o serviço for novo, crie-o em `Servicos.cs`.
3. Crie o método na tela correspondente em `src/Commands` e inclua a opção no `Tela.Menu`.
4. Se fizer sentido em scripts, crie a classe em `Cli/Comandos.cs` e registre-a em `Cli/Aplicativo.cs`.
5. Se a ação alterar o sistema, peça confirmação e, quando couber, ofereça o ponto de restauração.
6. Atualize o README, este documento e a [situação do projeto](SITUACAO.md).
