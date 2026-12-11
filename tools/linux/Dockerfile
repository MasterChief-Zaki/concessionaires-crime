# A Linux build and test box for Concessionaire's Crime: Ubuntu 24.04 with the .NET SDKs, PowerShell 7,
# Godot 4.7.2 .NET for Linux and its Linux export templates, Xvfb with Mesa's lavapipe (software Vulkan)
# for a windowed smoke check, and D-Bus with gnome-keyring for the keyring tests.
#
# Godot comes from a named build context, "godot", that run-in-docker.ps1 prepares from the official
# release files after checking them against the published SHA512-SUMS.txt:
#   godot/Godot_v4.7.2-stable_mono_linux_x86_64.zip
#   godot/templates/linux_release.x86_64, linux_debug.x86_64, version.txt
#   godot/SHA512-SUMS.txt
# Build it with: docker build --build-context godot=<that folder> -t concessionaire-linux tools/linux
FROM ubuntu:24.04

ARG DEBIAN_FRONTEND=noninteractive
ARG DOTNET_SDK=10.0.201
ARG GODOT_ZIP=Godot_v4.7.2-stable_mono_linux_x86_64.zip
ARG GODOT_TEMPLATES=4.7.2.stable.mono

# Tools, Godot's runtime libraries (X11, Wayland, audio, fonts, GL and Vulkan loaders), ICU for .NET,
# software rendering and a virtual display, and the Secret Service stack.
RUN apt-get update && apt-get install -y --no-install-recommends \
        ca-certificates curl git unzip tar gzip xz-utils findutils procps \
        libicu74 libssl3t64 zlib1g \
        libx11-6 libxcursor1 libxinerama1 libxrandr2 libxi6 libxext6 libxrender1 libxkbcommon0 libxkbcommon-x11-0 \
        libwayland-client0 libwayland-cursor0 libwayland-egl1 libdecor-0-0 \
        libasound2t64 libpulse0 libfontconfig1 libfreetype6 libdbus-1-3 libudev1 libspeechd2 \
        libgl1 libegl1 libgles2 libglx-mesa0 libgl1-mesa-dri libvulkan1 mesa-vulkan-drivers \
        xvfb xauth x11-utils \
        dbus dbus-x11 gnome-keyring libsecret-1-0 libsecret-tools \
    && rm -rf /var/lib/apt/lists/*

# PowerShell 7 from Microsoft's package repository for Ubuntu 24.04.
RUN curl -fsSL -o /tmp/packages-microsoft-prod.deb https://packages.microsoft.com/config/ubuntu/24.04/packages-microsoft-prod.deb \
    && dpkg -i /tmp/packages-microsoft-prod.deb \
    && rm /tmp/packages-microsoft-prod.deb \
    && apt-get update && apt-get install -y --no-install-recommends powershell \
    && rm -rf /var/lib/apt/lists/*

# The .NET SDKs: 10.0.201 (what the gate pins) and the 8.0 runtime the projects target, from Microsoft's installer.
ENV DOTNET_ROOT=/usr/share/dotnet \
    DOTNET_NOLOGO=true \
    DOTNET_CLI_TELEMETRY_OPTOUT=true \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=true
RUN curl -fsSL -o /tmp/dotnet-install.sh https://dot.net/v1/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh --version "$DOTNET_SDK" --install-dir "$DOTNET_ROOT" \
    && bash /tmp/dotnet-install.sh --channel 8.0 --install-dir "$DOTNET_ROOT" \
    && rm /tmp/dotnet-install.sh \
    && ln -s "$DOTNET_ROOT/dotnet" /usr/local/bin/dotnet

# A normal user, so paths and permissions are a player's, not root's.
RUN useradd --create-home --shell /bin/bash builder
ENV HOME=/home/builder

# Godot 4.7.2 .NET for Linux, checked again here, and the x86_64 Linux export templates.
COPY --from=godot SHA512-SUMS.txt $GODOT_ZIP /tmp/godot/
COPY --from=godot templates/ /tmp/godot/templates/
RUN cd /tmp/godot \
    && grep " $GODOT_ZIP\$" SHA512-SUMS.txt | sha512sum -c - \
    && unzip -q "$GODOT_ZIP" -d /opt \
    && mv /opt/Godot_v4.7.2-stable_mono_linux_x86_64 /opt/godot \
    && ln -s /opt/godot/Godot_v4.7.2-stable_mono_linux.x86_64 /usr/local/bin/godot \
    && mkdir -p "$HOME/.local/share/godot/export_templates/$GODOT_TEMPLATES" \
    && cp templates/linux_release.x86_64 templates/linux_debug.x86_64 templates/version.txt \
        "$HOME/.local/share/godot/export_templates/$GODOT_TEMPLATES/" \
    && chown -R builder:builder "$HOME/.local" \
    && rm -rf /tmp/godot

ENV GODOT=/opt/godot/Godot_v4.7.2-stable_mono_linux.x86_64

# The work tree and the NuGet cache live in named volumes; owned by builder from the start.
RUN mkdir -p /work /out "$HOME/.nuget/packages" && chown -R builder:builder /work /out "$HOME/.nuget"

USER builder
WORKDIR /work
