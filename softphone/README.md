# Softphone Nuvem JTi

Os clientes usam Liblinphone para voz e o Wazo para registro, mídia e rotas. O painel emite a ativação, limitada ao ramal e à empresa autorizados pelo perfil. No Windows, o instalador registra o protocolo `nuvemjti://`. Android e iOS registram o mesmo protocolo pelo manifesto do aplicativo.

O número da versão instalada fica no topo de **Configurações** ou **Ajustes** em Windows, Linux, Android e iOS.

## Ativação

Abra **Ramais → Softphone** na linha do ramal. No Windows, abra o link, instale a aplicação e use **Abrir aplicativo e ativar ramal** na mesma página. No celular, leia o QR com a câmera. O navegador mostra o download disponível e oferece a ativação após instalar.

O instalador é comum aos ramais. O QR e o link contêm a URL de ativação e um código de uso único com validade de 15 minutos. Um novo código substitui o anterior do mesmo ramal. O código viaja no fragmento do link, e o cliente o envia no corpo de um POST HTTPS. O banco guarda o hash. Após o resgate, somente o aplicativo recebe a senha SIP. O Windows guarda a conta com DPAPI, o Android usa Android Keystore e o iOS usa Keychain. O limite de aparelhos definido no ramal também se aplica ao softphone.

## Operação

- No Windows, **Discador**, **Contatos**, **Histórico** e **Configurações** ficam no menu lateral. O discador mantém o número chamado separado do destino da transferência.
- O catálogo traz ramais SIP ativos, URAs discáveis e filas com número interno. Ele usa uma credencial de leitura vinculada ao ramal e à empresa. Para liberar o catálogo em instalações anteriores, gere um novo código de ativação no painel.
- O Histórico mostra as ligações deste aparelho. É possível selecionar um número para discar de novo ou usar como destino da transferência.
- Os ganhos de recepção e do microfone são independentes e cada ajuste volta a 0 dB pelo seu botão Restaurar.
- **Consultar destino** deixa a chamada original em espera e inicia uma segunda chamada. É possível cancelar e voltar ou escolher **Concluir** depois que o destino atender. O cliente aguarda confirmação do SIP para mostrar a conclusão.

## Aparência e opções de telefonia

O Windows abre em coluna única, com navegação horizontal, cartão de chamada, discador e teclado de largura variável. O modo compacto reduz a largura da mesma composição. O tema claro ou escuro usa a variante correspondente da marca oficial com fundo transparente. Fechar ou minimizar recolhe o app à bandeja e mantém a telefonia ativa. O ícone da bandeja permite reabrir a janela ou escolher Sair para encerrar o aplicativo. O instalador registra o ícone da Nuvem JTi para o executável, o link de ativação e os atalhos da área de trabalho e do menu Iniciar. O Android e o projeto iOS têm ícone de aplicativo, interface adaptada à janela do celular e alternância de tema.

O transporte e a porta do ramal vêm do QR Code ou link. Em Configurações, é possível escolher explicitamente UDP, TCP ou TLS com a porta habilitada no Wazo. O aplicativo tenta registrar com o novo perfil e, se falhar, volta às opções anteriores. O transporte SIP não determina a criptografia da mídia.

Os perfis de codec disponíveis são Padrão, compatibilidade com G.711 A-law e μ-law ou Opus com G.711 como alternativa. O Windows mostra o codec negociado durante a chamada. O DTMF admite padrão, RFC 4733/RTP, SIP INFO ou RTP com fallback SIP INFO. A seleção de entrada, saída e toque é limitada aos dispositivos que o SDK apresenta. O Windows inclui teste de saída e ajustes independentes de ganho.

No Windows, Configurações apresenta Áudio, Telefonia e rede e Conta em seções próprias. O botão de aplicar fica abaixo das opções de áudio e telefonia. Ativar e remover a conta ficam na seção Conta. As colunas de Contatos e Histórico se ajustam à largura da janela.

### Vídeo entre ramais

A chamada começa por voz. Durante uma ligação ativa, **Ligar câmera** oferece vídeo ao outro ramal. O aparelho que recebe vídeo mantém a própria câmera desligada até a pessoa ativá-la. **Desligar câmera** interrompe a captura local e preserva a ligação. Android e iOS pedem acesso à câmera na primeira ativação e encerram a captura ao sair da tela ativa do aplicativo.

Os endpoints SIP envolvidos precisam compartilhar um codec de vídeo. Na Alfa, os ramais de laboratório 4812 e 4888 receberam `h264,vp8` junto com `alaw,ulaw` em `endpoint_section_options`. Os demais ramais mantêm a configuração de codec que já tinham. No Linux, o cliente só habilita vídeo se o motor instalado oferecer a política de receber vídeo sem ativar a câmera local.

Os modos `video-answer` e `video-dial` em `tests/softphone_windows_lab.cs` executam o teste de negociação no Wazo com dois perfis de laboratório passados por entrada padrão. Na Alfa, o cenário confirmou uma chamada de voz, a recepção de vídeo antes de ligar a câmera local, a negociação nas duas direções e a continuidade da chamada após desligar uma câmera. O teste usou uma fonte de imagem sintética. Câmera física, qualidade da imagem e troca entre Wi-Fi e rede móvel precisam de validação em aparelhos.

O MSI Windows 0.4.7 foi gerado para homologação. No Android 0.4.8, `assembleDebug`, `bundleRelease` e `lintVitalRelease` passaram, e a assinatura de upload foi verificada. O manifesto final mantém os tipos de serviço usados pelo aplicativo, `specialUse` e `microphone`. A compilação iOS 0.4.7 sem assinatura passou no GitHub Actions. [Execução iOS](https://github.com/nuvemjti/pabx-softphone-ios/actions/runs/46677624108)

## Publicação no painel

Consulte o [procedimento de publicação e atualização](../docs/softphone/publicacao.md) para obter os endereços ativos, versões e locais de armazenamento das chaves.

O download do instalador Windows 0.4.5 foi suspenso em 30/11/2026 após a detecção `Trojan:Win32/Wacatac.B!ml` no Microsoft Defender. O SHA-256 da amostra preservada é `7e5b25fcf3516955f9468af38d3a329e6173afa7e4e9f3a600af2d462758c53e`, igual ao registrado na publicação. A classificação ainda aguarda análise. A rota do executável responde HTTP 410 e a configuração da ativação omite o download do Windows. Android e Linux seguem disponíveis.

O envio da amostra pelo portal da Microsoft falhou antes da geração do protocolo. O MSI de homologação foi gerado separadamente, extraído com o Windows Installer e verificado pelo Defender junto com os arquivos extraídos. A inicialização do motor de telefonia e as entradas de dois atalhos e do link de ativação foram conferidas. O MSI de homologação ainda está sem assinatura e aguarda teste de instalação e desinstalação em um perfil limpo.

1. Aplique `panel/schema.sql` e publique os arquivos PHP e os dois scripts `softphone-*.js`.
2. Em `softphone.public_url`, defina a URL HTTPS do painel com barra final. Configure `softphone.downloads.windows`, `android`, `ios`, `linux_deb` e `linux_rpm` conforme os instaladores e as páginas de distribuição disponíveis. A ação **Configurar softphone** abre diretamente a ativação em uma sessão HTTPS e exige a permissão de consultar a senha SIP, além do acesso ao ramal.
3. Defina `softphone.sip_transport` de acordo com o Wazo. Os clientes precisam alcançar tanto o endereço HTTPS do painel quanto o host SIP. O endereço `localhost` do XAMPP serve ao Windows desta VM. Para o QR funcionar em celular, use um domínio alcançável pelo dispositivo e certificado confiável.

## Builds

- **Windows x64.** Execute `softphone/windows/build.ps1 -Sdk C:/caminho/SDK -Wix C:/caminho/WiX-3.14.1 -VideoRuntime C:/caminho/runtime-x64 -Output C:/caminho/entrega`. A pasta do runtime gráfico precisa conter `libEGL.dll`, `libGLESv2.dll` e `LICENSE` de uma distribuição compatível com janelas de desktop. Inclua os avisos de terceiros em `LICENSES.chromium.html` quando vierem na distribuição. A opção `-VoiceOnly` gera um cliente de voz. O WiX gera um MSI por usuário e o perfil do ramal fica fora da pasta do aplicativo. A referência de laboratório usa a Liblinphone 5.5.42.
- **Android.** Use JDK 17, Gradle 8.11.1, Android SDK 36 e o NDK r27d. Com o código-fonte do SDK da Liblinphone na tag `5.5.45` e seu AAR oficial, execute `softphone/android/native/build-camera2-aar.ps1` para compilar o plugin Camera2 com o patch de saída única. Passe `-Pcamera2PatchedAar=<caminho-absoluto-do-aar>` ao Gradle e execute `assembleDebug` para o APK direto ou `bundleRelease lintVitalRelease` para a Google Play. Assine o AAB de produção com a chave de upload cadastrada no Google Play.
- **iOS.** Em macOS com Xcode 26 ou posterior e XcodeGen, execute `bash softphone/ios/build.sh` para gerar o projeto e verificar a compilação para iPhone sem assinatura. Depois abra `softphone/ios/NuvemJTiSoftphone.xcodeproj`, selecione o time Apple da Nuvem JTi em **Signing & Capabilities** e use **Product → Archive** para enviar via TestFlight. Crie um registro de app separado com o identificador `br.com.nuvemjti.softphone` no mesmo time. O projeto fixa o pacote Swift 5.5.42. [Requisitos de envio](https://developer.apple.com/help/app-store-connect/manage-builds/upload-builds/)

  Na primeira beta, ative um ramal de homologação da Alfa pelo link do painel. Com o app aberto, confirme o registro, faça e receba chamadas, confirme áudio nos dois sentidos e teste DTMF, mudo e viva-voz. A versão inclui integração de áudio com o CallKit. Chamadas iniciadas com o app suspenso precisam da etapa de PushKit e APNs.

  Para desenvolver no Windows, o fluxo manual **Compilar softphone iOS** do GitHub Actions executa o mesmo script num ambiente macOS. O primeiro teste de compilação dispensa credenciais Apple. Uma build para o iPhone de homologação ainda precisa ser assinada e distribuída pelo time da Nuvem JTi. O fluxo fica em `.github/workflows/ios-build.yml` e precisa estar na branch padrão de um repositório no GitHub com Actions habilitado.

  O fluxo separado **Assinar beta iOS** espera os secrets `APPLE_DISTRIBUTION_P12_BASE64`, `APPLE_DISTRIBUTION_P12_PASSWORD` e `APPLE_APPSTORE_PROFILE_BASE64` no repositório privado. Ele verifica o perfil, usa um chaveiro temporário e exporta somente o IPA assinado para envio ao App Store Connect. O arquivo do certificado e a senha ficam fora do Git. A sintaxe do fluxo foi validada. A assinatura ainda depende de um certificado do time e de um perfil App Store Connect vinculado ao app.

A recepção em segundo plano depende do vínculo do aplicativo no Wazo, credenciais FCM e APNs da Nuvem JTi e integração nativa de chamada no Android e iOS. Os testes precisam cobrir voz nos dois sentidos, DTMF na URA, espera, mudo e transferência, além de rede móvel e tela bloqueada. [Desenho do push no Wazo](../docs/softphone/push.md)

Antes de publicar externamente, defina a distribuição sob AGPLv3 ou sob licença comercial da Liblinphone. A opção AGPLv3 traz obrigações de disponibilização do código correspondente. [Licenciamento da Liblinphone](https://www.linphone.org/en/faq/)

### Homologação do Windows Installer

Para assinar uma build, execute o script de build na máquina ou no agente de assinatura com `-SignTool`, `-SigningThumbprint` e `-TimestampUrl`. Use a URL HTTPS RFC 3161 fornecida pela autoridade certificadora. Use `-MachineCertificate` se a identidade estiver no repositório de certificados da máquina. O executável é assinado antes de entrar no MSI, e o pacote é assinado ao final. A validação Authenticode e de carimbo de tempo é obrigatória quando a assinatura é solicitada.

Em um Windows de teste com usuário sem instalação anterior, execute `softphone/windows/test-msi.ps1 -Msi <pacote.msi> -ReportDirectory <pasta>`. O ensaio verifica os atalhos, a associação do link, a inicialização do motor com uma conta sintética, a desinstalação e a preservação de dados no perfil. O parâmetro `-UnsignedLabBuild` permite testar um MSI de laboratório sem assinatura e mantém a proteção do Windows ativa. Em 30/11/2026, a revisão verificou a sintaxe e confirmou que a rotina recusa assinatura ausente por padrão e evita o perfil já instalado. O ciclo completo aguarda um Windows limpo e o certificado de publicação.

## Verificações

- `php tests/panel_softphone.php` usa tabelas temporárias no MySQL para testar escopo, reemissão, expiração, reuso e armazenamento por hash. Também cobre a exigência de uma URL HTTPS.
- Na Alfa, o teste HTTP do XAMPP autenticou no ramal 4888, abriu o gerador de QR, encontrou o download do Windows e resgatou o perfil real uma única vez com a CA do laboratório. A requisição HTTP simples foi rejeitada. O teste validou a entrega da credencial ao cliente HTTPS e preservou as configurações compartilhadas do XAMPP.
- No Windows, o pacote foi extraído, o Core da Liblinphone foi iniciado e a conta da Alfa chegou ao estado SIP registrado antes do encerramento. Essa verificação não origina chamadas.
- No Android, `assembleDebug` gerou o APK de laboratório e `apksigner verify` confirmou a assinatura de depuração. O uso em aparelho físico e a recepção com a tela bloqueada ainda precisam ser verificados.
- O projeto iOS inclui o provisionamento por link e o armazenamento no Keychain. O manifesto e a tag do pacote Swift foram conferidos. A compilação, a assinatura e os testes de chamadas dependem de macOS e de um iPhone.
- A revisão do layout consultou o catálogo real da Alfa pelo XAMPP com credencial de aparelho. O teste recusou uma consulta sem credencial e confirmou que o parâmetro `company` não altera a empresa autorizada.
- `tests/softphone_windows_lab.cs` usa as classes do cliente Windows e três ramais de homologação da Alfa. O cenário discou, recebeu chamada ativa, verificou ganhos independentes no motor, cancelou uma consulta e retomou a original. A segunda consulta recebeu confirmação SIP de transferência. O histórico local devolveu registros. A escuta física nos dois sentidos e os testes em Android e iPhone precisam de aparelhos.
- Na revisão compacta, o mesmo ensaio aplicou o transporte e a porta de homologação explicitamente, verificou a ordem PCMA/PCMU no SDK e o codec negociado na chamada. Com mídia de teste, a tecla 1 foi enviada em DTMF/RTP à URA 9001 e alcançou a fila e o ramal 4811. O ramal da Alfa está configurado para RFC 4733.
- A janela nativa foi renderizada em tema claro e no modo compacto escuro. A conferência verificou o cartão acima do discador, a largura do botão Ligar e o ciclo de minimizar e restaurar pela bandeja. A regressão SIP na Alfa voltou a passar com URA, retomada e transferência com consulta.
- O refinamento da janela verificou os pixels dos cantos dos botões em ambos os temas, listas sem rolagem horizontal e as três seções de Configurações sem recortes na altura padrão. Na altura mínima, o rodapé de aplicação ficou fora da área de rolagem.

Na revisão dos textos da versão 0.4.1, os seletores de codecs e DTMF exibem «Padrão». O pacote Windows foi extraído e iniciou o motor de chamadas no teste de inicialização. A assinatura do APK de laboratório e os downloads dos dois instaladores no XAMPP passaram.

### Android 0.4.2

O app organiza o discador, os contatos, o histórico e os ajustes em telas separadas. Chamadas recebidas e originadas abrem uma tela dedicada. Durante a ligação, ela oferece mudo, espera, viva-voz, DTMF, ajuste de áudio e transferência direta ou com consulta. Girar o aparelho mantém a sessão de telefonia. O atendimento desta versão depende de o aplicativo estar em primeiro plano.

O APK de homologação foi compilado com a versão 0.4.2 e teve a assinatura conferida contra a versão 0.4.1. A validação de áudio e do viva-voz em aparelho físico ainda precisa ser feita.

### Página de ativação e tela de chamada

O link de ativação mostra o ramal e a empresa enquanto estiver válido. O contador usa a validade fornecida pelo servidor, de até 15 minutos. A consulta pública recebe o código no corpo da requisição, retorna apenas os dados necessários e preserva o resgate de uso único. O fluxo foi verificado na Alfa em desktop e celular.

O Windows usa uma tela dedicada para chamadas recebidas e ativas, com teclado DTMF, volume, espera e transferência. A apresentação e o retorno ao discador foram verificadas em três larguras com estados simulados. No Android 0.4.3, foi ativado o toque do aparelho para novas chamadas. O teste em aparelho físico e o recebimento em segundo plano continuam pendentes.

### Android 0.4.4

O serviço de telefonia mantém o registro fora da tela do app, aparece como uma notificação permanente e tenta retomar o ramal salvo após a inicialização do Android. Para uma chamada recebida, o serviço usa o toque do aparelho e a vibração de chamada, de acordo com o modo de som. Nas versões que exigem permissão de notificações, ela é necessária para exibir os botões de atendimento quando o app está fechado.

É uma versão de homologação com serviço local de segundo plano. A entrega em Doze, após restrições de bateria do fabricante, após reinício e em chamadas reais com a tela bloqueada depende de validação em aparelho físico. O fluxo via push continua previsto para recuperar o registro quando o sistema tiver interrompido a conexão persistente.

### Ativação e clientes 0.4.5

- A página de ativação mostra o ramal, a empresa e a expiração, com o logo transparente. Os QR Codes ficam fechados inicialmente e o botão de cada plataforma exibe só o código selecionado. O QR de ativação em outro aparelho expira junto com o código.
- O Android trata a chamada recebida pelo evento da sessão SIP e usa uma notificação de chamada com ações de atender e recusar. No Android 14 ou superior, a permissão **Chamadas em tela cheia** pode ser aberta pelos ajustes do app. O APK de homologação foi compilado e teve a assinatura verificada. Na Alfa, o ramal 4811 foi configurado para aceitar dois registros e recusar o próximo enquanto ambos estiverem ativos. Toque, vibração e atendimento com a tela bloqueada aguardam validação em aparelho físico.
- Contatos pessoais ficam no aparelho e podem ser adicionados, editados ou excluídos. O catálogo da empresa é consultado ao abrir Contatos e a cada minuto enquanto a tela estiver aberta.
- No Linux, execute `softphone/linux/compile.ps1 -Output <pasta>` no Windows, copie a saída para um ambiente Linux e execute `bash package.sh <pasta-dos-pacotes>` com `dpkg-deb` e `rpmbuild`. O `.deb` tem como referência o Debian 12 amd64. O `.rpm` exige Mono, WinForms e as versões de bibliotecas indicadas nas dependências do pacote. A inicialização do motor e a abertura da janela foram verificadas em ambiente Debian isolado com X11. O RPM teve a integridade verificada. Instalação em uma distribuição RPM, áudio e chamadas no Linux ainda aguardam teste.
- O código do iPhone inclui a tela de chamada, contatos locais e a apresentação nativa de chamadas recebidas enquanto a sessão SIP estiver ativa. A compilação, a assinatura e a publicação exigem Xcode e acesso ao time Apple. O recebimento quando o sistema suspende o app exige integração e validação de VoIP push.
