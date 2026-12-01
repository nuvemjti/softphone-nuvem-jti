# Softphone Nuvem JTi

Clientes de telefonia para Android, iOS, Windows e Linux. O aplicativo recebe o perfil de um ramal de um painel compatível por um link de ativação HTTPS. Oferece chamadas, contatos, histórico, ajustes de áudio e vídeo entre ramais compatíveis.

## Compilar

| Sistema | Ferramentas e comando |
| --- | --- |
| Android | JDK 17, Android SDK 36 e Gradle 8.11.1. Execute `gradle -p softphone/android assembleDebug` ou `gradle -p softphone/android bundleRelease`. |
| iOS | Xcode 26 e XcodeGen. Execute `bash softphone/ios/build.sh` ou gere o projeto com `xcodegen generate` dentro de `softphone/ios`. A distribuição para aparelhos depende da assinatura do seu time Apple. |
| Windows | .NET Framework 4.8, WiX 3.14 e SDK x64. Execute `softphone/windows/build.ps1 -Sdk <sdk> -Wix <wix> -Output <saída>` no PowerShell. |
| Linux | Compile com `softphone/linux/compile.ps1 -Output <saída>`. No Linux, execute `bash package.sh <saída>` na pasta gerada com `dpkg-deb` e `rpmbuild`. O cliente usa Mono, X11 e as dependências do pacote. |

Para usar no seu PABX, configure um ramal SIP, mantenha o provisionamento em HTTPS e forneça ao app um link de ativação compatível com o protocolo implementado em `Enrollment.java`, `Enrollment.swift` e `AccountProfile.cs`.

## Licença e dependências

O código dos clientes Softphone Nuvem JTi está disponível sob a GNU Affero General Public License, versão 3. Consulte [LICENSE](LICENSE). As marcas Nuvem JTi identificam a distribuição oficial. Os componentes de terceiros conservam as suas licenças e atribuições.

As compilações usam o SDK de telefonia disponibilizado pela Belledonne Communications. O Android usa a versão 5.5.0, o iOS e o Windows usam 5.5.42 e o pacote Linux usa a biblioteca da distribuição. [Código-fonte do SDK](https://gitlab.linphone.org/BC/public/linphone-sdk) · [Pacote Swift 5.5.42](https://github.com/BelledonneCommunications/linphone-sdk-swift-ios/tree/5.5.42) · [SDK Android 5.5.0](https://download.linphone.org/releases/maven_repository/org/linphone/linphone-sdk-android/5.5.0/)

Suporte para usuários da distribuição Nuvem JTi. [Contato](https://nuvemjti.com.br/contato/)
