FROM mcr.microsoft.com/devcontainers/dotnet:8.0

# Extra OS packages
RUN apt-get update && apt-get install -y --no-install-recommends \
    git-lfs \
    && rm -rf /var/lib/apt/lists/*

# Cache directory owned by the non-root user, so a named volume inherits the ownership
RUN mkdir -p /nuget/packages && chown vscode:vscode /nuget/packages