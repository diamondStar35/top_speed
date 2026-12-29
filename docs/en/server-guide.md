# Top Speed Remake: Server Guide

This guide is for anyone running a Top Speed server: getting it, starting it, letting players
in, offering custom tracks and vehicles, installing it as a system service so it runs without
anyone logged in, keeping it up to date, and its settings.

Playing on a server, whether yours or anyone else's, is covered in the game guide,
`game-guide.html` in the `docs` folder that comes with the game: connecting, rooms, chat, the
communicator and racing.

## Why run a server

The server is a separate program from the game. Players connect to it with the game, create
and join rooms, chat and race through it, but the server itself does not drive a vehicle or
play.

Keeping it separate means a session does not depend on one player's game staying open. For a
public server, planned events, or anything that should stay available for a long time, it can
run on a machine nobody is playing on, and it can be restarted or updated on a schedule that
suits the people using it.

You do not need a server of your own to play online. Anyone can join an existing one, and the
game guide lists some run by community members.

## Getting the server

Server releases are on the project's releases page on GitHub
[here](https://github.com/diamondStar35/top_speed/releases/latest), alongside the game. There
are builds for Windows, macOS, Linux, Linux on ARM and ARM64, and Linux musl variants. Pick the
one for the machine the server will run on.

Unpack it into a folder of its own and keep its files together. This guide is in it too, as
`server-guide.html` in the `docs` folder. The server writes its settings,
its updates and anything else it needs into that folder, so it must be somewhere you can write
to, not a protected location such as Program Files.

### Getting it onto a Mac

Anything a browser downloads on macOS is marked as quarantined, and the server is not signed
with an Apple developer certificate, so a copy unpacked from a browser download is refused
with a message calling it damaged. There are two ways round that, and the first is easier.

Download and unpack it in Terminal, which applies no such mark:

```
curl -L -o tsServer.zip <download link>
unzip tsServer.zip -d tsServer
```

Or, if you downloaded it in a browser, clear the mark from the whole folder once, since the
runtime files beside the program carry it too:

```
xattr -dr com.apple.quarantine <folder you unpacked into>
```

Either way it is a first-install chore only. The server's own updates are downloaded and
unpacked by the server, which applies no mark, so a server that has been set up once stays
runnable through every update after it.

## Starting it

Run `TopSpeed.Server`. It creates `settings.json` beside itself on the first run and starts
listening straight away.

From a terminal that is `./TopSpeed.Server` on Linux and macOS, or `TopSpeed.Server` in a
command prompt on Windows. Starting it from a file manager instead differs by platform:

| | Start from the file manager with |
| --- | --- |
| Windows | `TopSpeed.Server.exe` itself. It opens its own console window. |
| macOS | `Start Server.command`, which Finder opens in Terminal. |
| Linux | `start-server.sh`, choosing **Run in Terminal** when the file manager asks. |

On macOS and Linux, opening `TopSpeed.Server` itself from the file manager does not give you
a window. macOS reads the dot in its name as a file extension and says nothing can open it. A
Linux desktop runs it, but with no terminal attached, so the server starts in the background
with nothing to show: it is running and serving players, and the way to reach it is to open a
terminal in that folder and run `./TopSpeed.Server` again, which attaches to it (see
"Attaching a window"). Choosing plain **Run** rather than **Run in Terminal** for
`start-server.sh` does the same.

The console prints what the server is doing and takes commands. Type `help` for the list.

| Command | What it does |
| --- | --- |
| `help` | List the commands. |
| `options` | Open the settings menu. |
| `players` | List connected players and their protocol versions, to see who is on and whether their game matches the server. |
| `version` | Show the server and protocol versions. |
| `update` | Check for a new version. See "Updating" below. |
| `service` | Install or control this server as a system service. |
| `shutdown` | Tell connected players the server is closing, then stop it. |

## Attaching a window

Run the program again from a folder that already has a server running and it does **not**
start a second one. If that server has no window of its own, yours attaches to it: everything
the server prints appears in your window, and commands typed there are answered by it.

That is how you reach a server nobody is typing at:

- a server installed as a service, on any platform;
- on Linux, a server started from the file manager without a terminal (see "Starting it").

A server running in a window of its own keeps its console to itself. Run the program again
beside one and it tells you the server is already running in another window and to use that
one, and stops. On Windows and macOS a server you start yourself always has a window, so there
attaching is for the service.

Only one window can be attached at a time. Run another while one is attached and it tells you
so at once. When the attached window closes, however it closes, the next one can attach.

In an attached window, `exit` closes that window and leaves the server running. `shutdown`
stops the server itself. That difference matters: `exit` is about the window, `shutdown` is
about the server.

## Command line options

With no options at all, the program starts a server, unless one is already running from this
folder, in which case it attaches to it (see "Attaching a window").

An option that configures the server, such as `--port`, means you want a server started with
it, so the program never attaches when given one. If a server is already running from this
folder, it says so and stops instead, without saving the option. `--attach` does the
opposite: it only ever attaches, and starts nothing. `--help` and the service options below
start nothing either. Passing an option also mirrors the log to the console.

An option it does not recognise stops it before it does anything: it says which one and shows
the help. The same goes for an option given without its value, such as `--port` on its own.
Nothing is started, so a slip can never leave a server running that you did not mean to start.

| Option | Effect |
| --- | --- |
| `--port <number>` | Port to listen on, 1 to 65535. |
| `--max-players <number>` | Maximum connected players, 1 to 255. |
| `--motd <text>` | Message of the day shown to players when they join. |
| `--log-level <levels>` | Comma separated: `error`, `warning`, `info`, `debug` or `all`. |
| `--log <levels>` | Alias for `--log-level`. |
| `--log-file <path>` | Write the log here. Starts a fresh file each run rather than appending. |
| `--attach` | Attach to the server running in this folder. If there is none, it says so and stops. |
| `-h`, `--help` | Show the built-in help. |

The first three are also saved into `settings.json`, so they stay in force on later runs until
you change them again.

These act on the service for this folder rather than starting a server:

| Option | Effect |
| --- | --- |
| `--service-status` | Say whether this folder is installed as a service. |
| `--service-install` | Install this folder's server as a service. |
| `--service-uninstall` | Remove it again. The folder itself is left alone. |
| `--service-start` | Start the installed service. |
| `--service-stop` | Stop it. |
| `--service-restart` | Stop it and start it again. |

They read the same way as the `service` command in the console: `service start` there,
`--service-start` here. The words also work the other way round, as in `--start-service`, so
there is no order to remember.

There is one more, `--service`, which you never need to type. It is how a service manager
starts the program, and the installer writes it into the registration. Typed by hand it does
nothing but explain itself.

## Letting players connect

The server uses two ports:

| Port | Default | Used for |
| --- | --- | --- |
| Gameplay | 28630 | Everything players do. This is the port they connect to. |
| Discovery | 28631 | Answering games on the same local network that are searching for servers. |

If you change the gameplay port, tell your players, because they have to give it as well as
the address. A saved server in the game has a port field of its own; when typing an address
with "Enter the IP address or domain manually", they put the port after it, as `host:port`.

A server takes players from your local network and from the internet at the same time; there
is no mode to choose. Which of them can reach it is decided by your router and firewall, not
by the server. Forward the gameplay port and players on the internet can join alongside those
at home. Leave it unforwarded and only your local network can reach it, which is the way to
keep a server private to the people there.

### On a local network

Start the server, then on any machine on the same network open the game and choose "Join a game
on the local network". The game asks every machine on the network whether it is running a
server, and yours answers on the discovery port.

If nothing is found, the server may still be working. Discovery can be blocked by router
settings such as AP isolation, client isolation or a guest network, by some VPNs, or by a
firewall. Connect by the server machine's local IP address instead, using "Enter the IP
address or domain manually" in the game. If that works, the server is fine and only discovery
is blocked. If it does not, allow the server program through the firewall on the server
machine, and check that the server is running.

Discovery also works over some virtual network tools, such as Radmin VPN, that put machines
in different places on one shared network.

### Over the internet

Players on the internet connect by address, either typed in or saved in the game, so the
gameplay port has to be reachable from outside. That usually means two things:

- forwarding the gameplay port on your router to the machine running the server;
- allowing that same port through the firewall on that machine.

The discovery port is not needed for this, and on a rented server or VPS you can ignore it.
Only forward it if you know your network setup needs it.

Then give players your public host name or IP address, and the port if it is not 28630. A
host name rather than a bare IP address keeps working when your connection's address changes;
free dynamic DNS services can provide one for a home connection.

If players can reach the machine but cannot join, check in this order: the address they are
using, the forwarded port, the firewall on the server machine, and whether the server is
actually listening on the port you expect. The server prints its port when it starts, and the
window title shows it too.

## What players can use

Four feature flags turn major features on or off for everyone on the server. They are all on
by default. Change them from `options` in the console, or in `settings.json` under `features`.

- `text_chat` enables global and per-room text chat. With it off, the chat shortcuts in the
  game have no effect and chat history stays empty for everything that happens after the flag
  is turned off.
- `voice_chat` enables the voice relay used by the communicator. With it off, communicator
  transmissions are silently dropped by the server; players can still turn their own
  communicator on, but no audio reaches anyone else. Media streamed through the communicator
  goes through this flag too.
- `custom_tracks` enables custom tracks across the whole server. With it off, room hosts cannot
  turn on the "Custom tracks" game rule, and the server's custom track catalog is not offered.
  Built-in tracks are unaffected.
- `custom_vehicles` enables custom vehicles across the whole server. With it off, room hosts
  cannot turn on the "Custom vehicles" game rule, and the server's custom vehicle catalog is not
  offered. Built-in vehicles are unaffected.

Even with `custom_tracks` or `custom_vehicles` on, a room only uses them once its host turns
on the matching game rule, which is off in every new room.

Changes to feature flags apply to whatever arrives after the change. A player in the middle of
a transmission, chat message or upload usually finishes it; the next one honours the new flag.

## Custom tracks and vehicles

The server can offer custom tracks and custom vehicles to every room on it. The game guide's
section on custom content explains what players see and how their game fetches what it needs.

### Tracks

Create a folder named `Tracks` next to the server program and put one complete track package
in it per track. A package is the whole folder you would put in the game's own `Tracks` folder:
the track's `.tsm` file and every sound or other file it refers to, in the same place relative
to the `.tsm`. A `.tsm` on its own is only enough for a track that uses no files of its own,
because the server finds a track's sounds relative to its `.tsm`.

Subfolders are searched, so a layout like `Tracks/<track name>/track.tsm`, plus whatever sound
folders the package needs, works, and you can group packages into folders of your own.

The server reads `Tracks` when it starts and again whenever a room host opens the custom track
list, so a package you add appears without a restart. A restart is still the cleanest way to
refresh after changing many at once. A package whose `.tsm` is broken or unsupported, or refers
to sound files that are not beside it, is skipped with a warning in the console.

### Tracks uploaded by room hosts

A room host can also upload a track from their own game, with "Upload a local track" in their
room. The server checks it and adds it to the same list, so other rooms can choose it too.

Uploaded tracks are kept in the server's memory, not written to disk. They last until the
server stops, so a restart or an update clears them. The server also keeps no more than 50
custom tracks in memory at once, and when it needs room it drops the one used least recently,
never one a room has chosen. Tracks in the `Tracks` folder come back the next time the folder
is read; uploaded ones do not. **A track you want to keep offering belongs in the `Tracks`
folder.**

A track package can be at most 32 MB, and no single file in it more than 8 MB.

### Vehicles

Put custom vehicles, `.tsv` files with their sound files, in a folder named `Vehicles` next to
the server program. Subfolders are searched here too. Changes are picked up the next time
someone lists the custom vehicles.

There is no way to upload a vehicle to a server, and that is deliberate. Uploading would let
anyone add a vehicle to the list, including one with a familiar name but far better
performance, so which vehicles a server offers stays with whoever runs it.

## Running as a service

A service starts with the machine and keeps running when nobody is logged in, which is what
you want for a server people rely on.

Each folder gets its own service, worked out from where the server lives, so two servers on
one machine can both be installed without naming either.

Type `service` for a menu, or add the verb to skip it: `service install`, `service uninstall`,
`service start`, `service stop`, `service restart` or `service status`. The command line
options above do the same thing without opening a console.

### Windows

`service install` asks for administrator rights and installs it. The service runs as
`NT AUTHORITY\LocalService`, not as you and not as an administrator, and is set to start with
the machine.

That account is chosen for two reasons. Windows will only run a service as a named person if it
is handed that person's password to store and reuse, and nothing here will ever ask you for one.
And a program listening for players from the internet is the last thing that should be carrying
your account: as `LocalService` it cannot read your documents or act as you on the network, so a
server that is broken into does not take you with it.

Installing grants that account permission to write **inside the server folder**, which is what
lets the server update itself in place. It is given nothing outside that folder. So anything the
server needs to write has to live inside it, and the log is where this usually shows up: a path
somewhere else, such as your Documents folder, works when you run the server yourself and
produces nothing at all once the same folder is running as a service (see "Logging" below).

### Linux and macOS

Here the service is reached with `sudo` and in no other way:

```
sudo ./TopSpeed.Server --service-install
```

That writes the systemd unit or launchd job where the system keeps them, loads it, and reports
what it registered. The service is registered to run as **the account that owns the server
folder**, which is you and not root, however you became root to install it — `sudo` or `su`
both work. That matters: a server running as root leaves files in its own folder that your
account cannot replace when it updates. The sections below cover the details, including a
machine with no `sudo` and one where root is the only account.

The service starts as soon as it is installed. The exception is when you still have a server
open from the same folder, since only one can run there. The service is then installed without
being started, and says so: close that server and use `--service-start`, or leave it to start
with the machine.

On Linux this needs a system that uses systemd, as nearly all of them do.

`--service-uninstall`, `--service-start`, `--service-stop` and `--service-restart` work the same
way. Run any of them without `sudo` and nothing happens except that you are told the command to
run, with the full path already filled in so you can paste it from wherever you are.

The `service` command inside a running server does not open a menu here, because everything in
one needs root and the server cannot obtain it while it is running. Instead it tells you where
the service stands and what to run to change it. Ask for `service stop` and you are told whether
it is even running before being given the command.

The exception is a server that is itself running as root, which is allowed where root is the
only account. That one can carry all of it out, so it gets the same menu Windows gets.

### Which account runs the server

**Run the server as one account and keep it that way.** `sudo` belongs on the service options
above and nowhere else.

Starting the server itself with `sudo` is refused. The reason is worth understanding, because it
is not about security. A server started as root writes its settings, its log, its control socket
and its own updates into the folder **as root**, while the folder itself still belongs to you.
Your account can no longer replace those files. Nothing complains at the time; it surfaces later
as settings that will not save, or an update that stops partway and reports that the folder may
hold parts of two versions.

The same applies to `su`, which switches your whole shell to another account using *that*
account's password rather than running one command with your own. It leaves no record of who you
were before, so nothing in the environment can tell it apart from a genuine root login. The
server does not rely on that record: it asks the system who owns the folder, which is the same
question asked properly. A server started after `su` in your own folder is refused just as one
started with `sudo` is.

### Installing on a machine without sudo

Not every Linux system gives your account `sudo`. Some installers offer to set a root password,
and setting one leaves your own account **out of `sudo` entirely**; Debian's is one of them.
Minimal and server installs sometimes leave `sudo` out altogether. On such a machine
`sudo ./TopSpeed.Server --service-install` fails, usually with "is not in the sudoers file" or
"command not found", and `su` is the ordinary way to become root.

That works. Become root however that machine expects, then install from the server folder:

```
./TopSpeed.Server --service-install
```

Plain `su` keeps you in the folder you were in. `su -` starts you in root's home folder instead,
so go back to the server folder first. Either way, type `exit` afterwards: everything typed in
that shell runs as root until you leave it. To run just the one command and come straight back,
use `su -c "./TopSpeed.Server --service-install"` from the server folder.

The service is registered to run as the account that owns the server folder, which is you, not
root, because that is read from the folder itself rather than from how root was reached.

If you would rather have `sudo` anyway, become root and add yourself to the group your system
uses for it, then log out and back in. That group is `sudo` on Debian and Ubuntu, and `wheel`
on Fedora, Arch and many others:

```
usermod -aG sudo yourname
```

If `sudo` itself is not installed, install its package first with the system's package manager.

### When root is your only account

Then none of this applies and the server runs normally. That is common on a rented server handed
over with root as its only login, and inside containers. The problem needs an ordinary account
that owns the folder and is then locked out of it, and where no such account exists there is
nobody to lock out.

The server settles this by asking who owns the folder it is running from. Root running in a
folder that belongs to root is the account there is, and nothing is refused. Root running in a
folder that belongs to you is the mistake, however root was reached, and is.

Installing the service is unaffected either way. That runs as root deliberately, registers the
service to run as whoever owns the folder, and exits.

`service status` needs no `sudo` at all. It says whether the service is installed, whether it is
running and whether it starts with the machine. For more detail than that, use the name it
gives you: `systemctl status <name>` on Linux, or `launchctl print system/<name>` on macOS.

### Where it cannot be installed

The server updates itself in place, so it must run from a folder it can write to. Installing
from a protected location such as Program Files is refused, because giving a service write
access inside one would let anything that can write there run as that service later. Move the
folder somewhere you created yourself and install from there.

### Starting or restarting from an attached window

On Windows, if you are attached to a running server and ask for `service start` or
`service restart`, the folder is handed over rather than the request being refused. The running
server stops, the service starts, and the same window attaches to the service, so you do not
lose the console. This does not arise on Linux or macOS, where the service is controlled from
outside the server rather than from inside it.

## Updating

### Update checking

The `StartupUpdateMode` setting decides whether, and how, the server looks for new versions.
It takes one of three values:

| Value | Behaviour |
| --- | --- |
| `off` | Never checks. The server makes no update requests at all. This is the default. |
| `notify` | Checks shortly after startup and once a day after that. When a new version exists it says so and does nothing else, leaving the decision to you. |
| `auto` | Checks on the same schedule, and installs a new version by itself once no players are connected. |

In the console this is the "Update checking" entry under `options`. A change takes effect
the next time the server starts.

### Installing an update

Type `update` to check on demand. This works in every mode, including `off`.

Approving an update is always the second thing you type, so nothing installs because of one
mistyped word:

1. `update` shows what has changed and tells you what to type next.
2. `update` again approves it. When players are connected the install waits until the last of
   them disconnects rather than interrupting a race, and the server says so. When nobody is
   connected it installs immediately.
3. `update` after that reports what is scheduled; it never starts a second one.

If the download fails, or the server cannot reach the internet when it comes to install, the
update stays approved and is tried again an hour later.

Type `update --force` when you do not want to wait. It runs the update through to the end
from wherever it has got to: at a server with nothing pending it checks, downloads and
installs in one go, and any connected players are disconnected. If the server is instead
waiting to re-check a download, that check happens straight away.

In `notify` mode the server tells you when a version is available; the steps above are then
exactly the same. In `auto` mode it does all of it by itself, and the same waiting applies:
the server holds the update until it is empty. Because a restart leaves the server empty,
restarting is usually the quickest way to get a waiting update applied.

### When a download is not available yet

A new version appears in the update list as soon as it is tagged, but the files to download
are only published once that version finishes building. In between, the server reports that
the download is not available yet and checks again, first after twenty minutes, then after
forty, then hourly. It says so each time, until it either succeeds or gives up after
twenty-three hours.

This is normal for a short while after a release. If it never resolves, that version's build
did not complete, and the server returns to its usual daily schedule.

### When you started the server yourself

On **Linux and macOS** the update happens in the window you were already using. The server hands
that window over to the update rather than exiting, so the updater's own output appears there,
and when it finishes the new server starts in the same place. You keep the console throughout,
and it works the same way however many times the server updates.

On **Windows** the update also comes back in the window you were using, when you started the
server from File Explorer. The server can't wait in that window itself, because Windows locks
the files it is running from and the updater has to replace them. So before it closes, it hands
the window to a small Windows PowerShell script and says the server will start again there.
The script waits for the server to close and the update to finish, then starts the server
again in the same window. If the update failed, it starts the version that is still there, so
the server comes back either way. If the server then stops with an error, the window says so
and waits for you to press Enter before closing.

If you started the server by typing its name at a Command Prompt or PowerShell prompt, the
prompt comes back as soon as the server closes, and a script sharing that window would compete
with the prompt for your keystrokes. So there the updated server opens in a **new console
window** instead, and your original one returns to its prompt. If you would rather not have
windows come and go, install the server as a service, which is the better answer on every
platform.

### When the server is a service

The server stops, the files are replaced, and the service is started again. It is usually
back within a few seconds.

### When you typed update in an attached window

An attached window is a viewer onto a server that has no window of its own — a service, or a
server started from a file manager. The update itself is the same as for a service: the
server leaves, the files are replaced, and it comes back where it was, which is nowhere you
can see. What the attached window does about that differs by platform.

On **Linux and macOS** the window says the server is updating, waits, and attaches again by
itself when the server is back, so you see the new server's banner in the window you typed
`update` in. It becomes the updated program in the process, so nothing in that window is
left running old code.

On **Windows** the program in the window cannot wait itself: the files the updater has to
replace are the very ones it is running from, and Windows keeps them locked for as long as it
runs. So it hands the window to a small Windows PowerShell script and leaves. The window says
the server is updating, goes quiet for a few seconds, and then attaches again by itself, the
same as on Linux and macOS. If it cannot attach, it says why and waits for you to press Enter
before closing.

That only happens when you started the program from File Explorer. If you started it by typing its name at a Command Prompt or PowerShell prompt,
the prompt comes back as soon as the program leaves, so the window just says the server is
updating and returns you to the prompt. Run the program again once the update is done and you
attach to the updated server.

### If you run the program during an update

It tells you an update is being installed and stops, without starting anything. This is
deliberate. There is nothing to attach to at that moment, and starting a second server would
take the folder the updater is still writing into.

What it suggests depends on what is being updated. After a service update you are told to run
it again in a moment to attach. After an update to a server you started yourself, you are told
to leave it alone, because that server comes back by itself — in the window it was already in,
or on Windows in a new one if it was started from a prompt.

### Files the update keeps

While an update is being written, a file named `.updating` sits in the folder. It disappears
when the update finishes. If the server ever reports that an update did not finish, that file
outlived the program writing it, which means the folder may hold parts of two versions.
Running the update again puts it right.

A file named `.last-update` records which version was most recently handed to the updater, and
when. It does two things. It stops the server checking for updates again in the first few
minutes after an install, since it asked that question on its way in. And it lets the server
notice a version that was installed here but never arrived: if it comes back still reporting the
older version, the build is not doing what its name says, so the server says so once and stops
installing that version by itself rather than fetching the same build every day.

That is not an off switch. A newer version installs as usual, `update --force` installs the
refused one anyway, and deleting the file forgets the whole thing.

The program that replaces the files is `TopSpeedUpdater`, beside the server. It unpacks the
update into a temporary folder inside the server's folder, checks it, and only then replaces
the files. It replaces itself too, so a fix to it reaches every server through the ordinary
update. On Windows it works from a temporary copy of itself while it does this. A folder set up
before it had that name still has the old `Updater`; that one runs the next update and brings
`TopSpeedUpdater` in with it.

If an update is cut off partway, the next one clears away what it left behind.

## Looking after a live server

Avoid disruptive changes while players are preparing or racing. An update approved with
`update` already waits for the last player to leave, and the server comes back by itself. For
anything else that needs a restart, such as a different port, announce it first, wait for the
current race to finish, stop the server with `shutdown`, make the change, and start it again.

After an update or a change to its settings, try the server before inviting players back:
connect with the game, create a room, start a short race, finish or leave it, then disconnect
and connect once more. That short check catches the usual mistakes: a wrong port, a blocked
firewall, missing content, a version players cannot connect with, or a server that starts but
cannot actually host a room.

## Settings

The server keeps its configuration in `settings.json`, saved beside the server program. It is
created with defaults the first time the server runs. Everything here can also be changed from
the console by typing `options`. Update checking is described under "Updating" above.

Ports are safest changed with a restart straight after, because connected players and your
router's forwarding already depend on the old values.

### Logging

`LogFile` turns on a log file. Leave it blank, which is the default, and nothing is written
to disk.

- A bare file name or a relative path is written next to the server program.
- An absolute path is used exactly as written.

**Keep the log inside the server's own folder.** On Windows this is a requirement once the
server is installed as a service: it runs as a limited system account given write access to that
folder and to nowhere else, so a path anywhere outside it produces no log at all. The catch is
that the same path works perfectly when you run the server yourself, so it can look as though
logging is broken only sometimes. Nothing stops you setting one; it simply will not be written.
"Running as a service" above explains why the service runs under that account.

On Linux and macOS the systemd unit and the launchd job both run as the user who installed them,
so a log anywhere that user can write works as it always did. Keeping it beside the server is
still worth doing, since the log then moves and backs up with the folder it belongs to.

A log configured here appends, so it survives restarts and is still readable later. This
matters if you run the server with its window hidden, since it is the only place messages
remain after the fact.

`LogLevel` decides how much goes in, as a comma separated list of `error`, `warning`, `info`,
`debug`, or `all`. Blank means `error,warning,info`, which is what a server logs unless you
say otherwise. In the console the "Log level" entry under `options` offers three:

| Choice | What it is for |
| --- | --- |
| `error,warning` | A server you want to hear from only when something is wrong. |
| `error,warning,info` | The default. Races, players, updates. |
| `all` | Adds `debug`, which is verbose and mostly per-race. |

These are the words `--log-level` takes, and they are written and shown the same everywhere:
in the settings file, in the menu, and on the command line. Any combination can be written into
the setting; the menu offers the three worth having a menu for.

`debug` is where the server records the things it does that normally go unsaid, and the update
check is the clearest example: a check that finds nothing says nothing at the other levels, so
with `all` you can see the check happen and see what it decided. Expect a busy log during races.

Both the "Log file" and "Log level" entries take effect the next time the server starts.

On the command line, `--log-file <path>` logs to that path for one run instead of the
configured one, starting a fresh file rather than appending, and `--log-level` (or `--log`)
overrides the levels. See "Command line options" above.

### Other settings

| Setting | Meaning |
| --- | --- |
| `Language` | Language used for server messages. |
| `Port` | Port players connect to. Default 28630. |
| `DiscoveryPort` | Port used to answer games searching the local network. Default 28631. |
| `MaxPlayers` | Maximum connected players. |
| `Motd` | Message of the day shown to players when they join. |
| `UpdateRuntimeAssetTag` | Which build to download when updating. `auto` picks the one matching this machine. |
| `features` | Turns custom tracks, custom vehicles, text chat and voice chat on or off for the whole server. See "What players can use" above. |
| `moderation` | Call sign rules: maximum length, whether repeated letters are blocked, and whether duplicates are allowed. |

`Port`, `MaxPlayers` and `Motd` can also be set from the command line with `--port`,
`--max-players` and `--motd`. What you give there is saved here, not used for one run only.
