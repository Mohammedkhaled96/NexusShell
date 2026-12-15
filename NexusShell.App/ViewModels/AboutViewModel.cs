using NexusShell.Core;

namespace NexusShell.App.ViewModels
{
    public class AboutViewModel : ViewModelBase
    {
        private string _appVersion;
        public string AppVersion
        {
            get => _appVersion;
            set => SetProperty(ref _appVersion, value);
        }

        public string AboutText => GetAboutText();

        public AboutViewModel()
        {
            _appVersion = AppInfo.VersionShort;
        }

        // Interpolated verbatim string: the version comes from AppInfo (Directory.Build.props).
        // The text must not contain literal braces.
        private string GetAboutText()
        {
            return $@"PRODUCT INFORMATION
--------------------------------------------------
Product Name:    NexusShell
Version:         {AppInfo.VersionShort}
Architecture:    .NET 10 / WPF / Windows ConPTY / WebView2

WHAT'S NEW IN {AppInfo.VersionShort}
--------------------------------------------------
- Flows manager, rebuilt: install, update and uninstall 33 developer tools
  in 6 categories, or run quick system checks. Each tool shows whether it is
  installed and its version; progress and results are announced.
- Shift + Enter now starts a new line in the Command Input box at the
  prompt; Enter runs all the lines in order. Up and Down move between the
  lines, and Down past your newest command brings back what you were typing.
- Terminal fixes: the output follows new text only while you are at the
  bottom, switching shell starts a clean view, commands complete reliably,
  pasted text reaches a running program, and Find in Output (Ctrl + F) opens.
- Ctrl + T, Ctrl + O, Ctrl + L and F5 keep working with your own shortcuts,
  and Settings apply as soon as you press Save.
- Alias, Snippet and SSH managers save deletions and ask before closing
  with unsaved changes.
- Lists announce item names, the API Tester marks a 404 as a failure, and
  API Tester secrets are encrypted at rest.

CONTINUED IN {AppInfo.VersionShort}
--------------------------------------------------
- Authentic terminal streaming to PowerShell, CMD, WSL and interactive CLIs,
  with the selected menu item announced as you move.
- Dynamic PowerShell autocompletion with positional speech feedback.
- Quiet typing and subtle sound cues that never cut each other off.
- Clean, accessible HTML command blocks rendered in WebView2 with xterm.js.
- Bilingual & RTL Arabic layout support with preserved reading order.
- Integrated AI assistance (Groq) and built-in HTTP API Tester.
- Full suite of managers: SSH, aliases, snippets, environment variables,
  shortcuts, and themes.

ABOUT THE PROJECT
--------------------------------------------------
NexusShell is a professional-grade terminal environment engineered for performance, accessibility, and modern workflow integration. It bridges the gap between legacy command-line interfaces and modern, screen-reader-first user experience standards.

DEVELOPMENT TEAM
--------------------------------------------------
Lead Developers:
- Mohammed Khaled
- Farid Mohammed

This software is provided 'as-is', without any express or implied warranty.
";
        }

    }
}