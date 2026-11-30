NETWORK CONTROL — FIXED ADAPTER + MODERN WINDOW UPDATE
=======================================================

ERROR FROM THE SCREENSHOT
-------------------------
The old build attempted to enable Ethernet using a hard-coded netsh interface
alias. Windows returned the localized error "The network connection does not
exist." The dialog incorrectly prefixed that netsh output with "Windows
Firewall rejected the command."

This build uses Windows Win32_NetworkAdapter WMI Enable/Disable methods first.
This avoids relying on the localized interface alias. If WMI cannot change
the adapter state, the app falls back to netsh using the actual connection
name read from Windows. Error messages now clearly identify the failed
operation. If the configured adapter name cannot be found, the error lists
the connection names Windows currently reports.

MODERN UI
---------
- One animated ON/OFF switch for Ethernet.
- One animated ON/OFF switch for blocking 192.168.13.101.
- Minimize and close buttons have smooth hover/press transitions.
- Minimize fades out; restoring from the taskbar fades back in.
- Close fades out before exiting.
- High-quality anti-aliased card and control drawing.
- Windows 11 uses DWM native rounded top-level window corners.
- Older Windows versions use a rounded-window-region fallback.
- Window can be dragged from the title/header area.

RESPONSIVENESS
--------------
- Adapter actions, firewall actions, and status reads run on worker threads.
- Connectivity probes do not block the UI.
- Status refresh continues every 3 seconds.
- Link negotiation and DHCP can still take additional time after Ethernet is enabled.

FIREWALL
--------
- IP switch ON creates inbound and outbound block rules for 192.168.13.101.
- IP switch OFF removes only Block_Teacher_In and Block_Teacher_Out.
- Firewall and Ethernet switches operate independently.

BUILD ON WINDOWS
----------------
1. Extract all files from this ZIP into a new folder.
2. Double-click Build-NetworkControl-Fixed.bat.
3. Press Y to launch after a successful build.
4. The EXE is created at dist\NetworkControl.exe.
5. Run-NetworkControl-Fixed.bat launches the built EXE later.
6. Windows UAC asks for Administrator permission.

REQUIREMENTS
------------
- Windows 10 or Windows 11.
- .NET Framework 4.x runtime (4.8 recommended).
- .NET Framework C# compiler (Developer Pack 4.8 recommended).
- WMI / System.Management available.
- Configured adapter alias: 乙太網路.

IMPORTANT
---------
This Linux environment cannot execute or validate a Windows EXE. The source
package is updated, but the EXE must be compiled and tested on your Windows PC.
If the adapter error persists, send the exact new dialog text; it will now
include Windows' detected connection names and more precise WMI/netsh failures.
