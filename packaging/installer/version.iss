; NexusShell installer version, shared by NexusShell_setup.iss and
; NexusShell_silent_setup.iss through #include.
;
; Must equal <NexusShellVersion> in Directory.Build.props: the CI workflow fails
; when the two differ, so bump both together. An ISCC /DMyAppVersion=x.y.z
; override still wins (the Release workflow passes the tag's version that way).
#ifndef MyAppVersion
  #define MyAppVersion "4.1.1"
#endif
