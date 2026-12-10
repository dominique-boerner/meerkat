# Docker

The Docker widget lists the containers of this computer and of other machines, reports the ones that crashed, and scans their images for known vulnerabilities. It needs no Docker Desktop.

![The Docker page with the containers of this computer and of a machine that is only read](../images/docker-dark.png)

## At a glance

- Lists all containers of a WSL distribution, on Linux those of the computer itself, with status,
  CPU and memory usage
- Shows the containers of other machines as well, reached over SSH, one section per machine that
  can be folded up
- Start, stop and restart containers from the panel; other machines are read-only unless you allow it
- Live log viewer with text filter, stdout/stderr toggles, pause, and a bounded line buffer
- Reports a container that crashed, with its exit code or that it ran out of memory; a container
  you stopped yourself, with `docker stop` or from anywhere else, is not reported
- Warns about containers stuck in a restart loop and reports an unreachable WSL distribution, host
  or Docker daemon as an error
- Scans the images of your containers for known vulnerabilities with Trivy, once a day and whenever
  a new image appears, and reports critical ones with the image they come from and what fixes them

## What you need

On Windows, WSL 2 with Docker Engine installed **inside** a distribution; Docker Desktop is not
required. On Linux and macOS, the `docker` of the computer itself. For other machines: the OpenSSH
client of the system and an SSH user who may use Docker on the host.

## How it talks to Docker

On Windows the widget talks to Docker exclusively through `wsl.exe`, for example
`wsl -d <distribution> --exec docker ps -a --format json`. Select the distribution in the settings;
by default the WSL default distribution is used. On Linux and macOS it runs the `docker` of the computer
itself. The user Meerkat runs the commands as must be
allowed to use Docker without `sudo`.

*Refresh* sets how often Docker is asked: *Fast* lists containers every 2 seconds, *Normal* every 5
and *Economical* every 15. Other machines are asked less often on their own, every 10, 20 or 60
seconds, because every request opens an SSH connection.

## Crashed containers

A container that ends on its own while Meerkat watches is reported as crashed, with a card in the
status bar, until it runs again or is removed. To tell a crash from a stop, Meerkat asks Docker for
the latest events of that container: an end that `docker stop`, `kill` or `restart` asked for is not
a crash, and neither is a container that finished with exit code 0. What ended before Meerkat
started, or while Docker itself was restarted, is not reported.

## Containers of other machines

To see the containers of another machine, enter it under [Machines](../use/machines.md) and add it
with *+ Add a machine …* on the Docker page. Meerkat then runs the docker CLI on that machine.
Nothing is installed there unless you ask for it, and no port besides SSH is used.

- The user you sign in with must be allowed to use Docker there, which usually means being in the
  `docker` group. Bear in mind that this is close to root access to the host.
- A machine is read-only by default: you see containers, figures and logs, but cannot start, stop or
  restart anything. Allow that under *Edit* if you want it.

## Scanning images for vulnerabilities

![The Security tab with the images of two systems and how many critical and high vulnerabilities each has](../images/docker-security-dark.png)

The *Security* tab of the Docker page lists the images your containers were created from and what
[Trivy](https://trivy.dev) finds in them. The scan runs on the machine the images are on, be it the
WSL distribution or another machine, so no image is copied anywhere.

- Meerkat uses a Trivy that is already installed. Where there is none, *Install Trivy* on the tab or
  in the settings downloads a fixed release from Trivy's GitHub releases, checks it against a
  checksum that is part of Meerkat, and puts it into `~/.local/share/meerkat/trivy` of the user
  Meerkat works as. That needs no root rights and changes nothing else on the machine; delete the
  folder to remove it again.
- All images are scanned once a day at the time set in the settings, and a new image as soon as it
  appears. This computer is not scanned while it runs on battery unless you ask for a scan.
- Another machine is only scanned if you switch that on under *Edit*. A scan takes some of its
  processor time, which is why it is off by default.
- Vulnerabilities from the severity you choose, critical by default, are reported in the status bar.
  Select an image on the tab to see which package to update to which version. By default only
  vulnerabilities with an available fix are shown, because the others leave nothing to do.
- The crossed-out eye next to a vulnerability ignores it: it is taken out of the counts and reports on every system. Ignored ones are
  listed in the settings and can be restored there.
- Results are kept in `%LocalAppData%\Meerkat\docker-image-scans.json` and can be deleted at any time.
