[Setup]
AppId={{8D6B4A2E-7A4D-4F3A-9C35-1B4D8E7A2026}
AppName=Presenter
AppVersion=1.0.2
AppPublisher=thruqelabs
AppPublisherURL=https://codeberg.org/thruqelabs
AppSupportURL=https://codeberg.org/thruqe
DefaultDirName={autopf}\Presenter
DefaultGroupName=Presenter
AllowNoIcons=yes
LicenseFile=LICENSE
OutputDir=dist
OutputBaseFilename=Presenter-1.0.2-Setup
SetupIconFile=Assets\Presenter.ico
UninstallDisplayIcon={app}\WinUiStarter.exe
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Presenter"; Filename: "{app}\WinUiStarter.exe"; IconFilename: "{app}\Assets\Presenter.ico"
Name: "{group}\Uninstall Presenter"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Presenter"; Filename: "{app}\WinUiStarter.exe"; IconFilename: "{app}\Assets\Presenter.ico"; Tasks: desktopicon

[Run]
Filename: "netsh"; Parameters: "advfirewall firewall delete rule name=""Presenter HTTP Output"""; Flags: runhidden waituntilterminated
Filename: "netsh"; Parameters: "advfirewall firewall add rule name=""Presenter HTTP Output"" dir=in action=allow program=""{app}\WinUiStarter.exe"" enable=yes profile=any"; Flags: runhidden waituntilterminated
Filename: "{app}\WinUiStarter.exe"; Description: "{cm:LaunchProgram,Presenter}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "netsh"; Parameters: "advfirewall firewall delete rule name=""Presenter HTTP Output"""; Flags: runhidden waituntilterminated; RunOnceId: "RemovePresenterFirewallRule"
