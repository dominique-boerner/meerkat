# Server

The Server widget watches Linux machines over SSH: whether they answer, how busy they are, how full their disks are, and whether their services run.

## At a glance

- Monitors Linux machines over SSH: reachability, CPU with a 30-minute history, load, memory, disk
  usage and the state of systemd services
- Uses the OpenSSH client of the system, so your `~/.ssh/config`, SSH agent and `known_hosts` apply
- Reports unreachable hosts and nearly full disks, and refuses to connect when a host key changed
  until you have verified the new one
- Opens a terminal session on a host with one click

## What you need

The OpenSSH client of the system, which Windows ships as `ssh.exe`, and SSH access to the hosts. The
hosts must run Linux.

## Setting it up

Enter the machine under [Machines](../use/machines.md), then open the *Server* page of the settings
and add it with *+ Add a machine …*. If the key of a machine changes later, the machine is blocked
and the panel shows the new fingerprint for you to verify.

Each check is a single SSH call that reads `/proc`, `df` and `systemctl is-active`. Nothing is
installed or changed on the machine. Per machine you can list the systemd services to watch and set
the disk usage at which Meerkat shows a hint or an error. *Refresh* sets how often the machines are
checked: every 15, 30 or 120 seconds.

A machine that is switched off from time to time can be ticked as *May be switched off*. While
nothing answers at its address it is then shown grey as off, without a notice. A refused sign-in, a
changed host key or a full disk are reported as for any other machine.
