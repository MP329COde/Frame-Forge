FROM mcr.microsoft.com/dotnet/sdk:10.0.404@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FrameForge.Core/ src/FrameForge.Core/
COPY src/FrameForge.Infrastructure/ src/FrameForge.Infrastructure/
COPY src/FrameForge.Server/ src/FrameForge.Server/
COPY catalog/ catalog/
RUN dotnet publish src/FrameForge.Server/FrameForge.Server.csproj -c Release -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:e4f02c02f087efd118ac2d279306df7ef2c686945dd9e42e53a5666564830cd7
WORKDIR /app
COPY --from=build --chown=1654:1654 /publish/ ./
RUN mkdir /data && chown 1654:1654 /data
USER 1654:1654
ENV FrameForge__DataDirectory=/data ASPNETCORE_URLS=http://127.0.0.1:8080
ENTRYPOINT ["dotnet", "FrameForge.Server.dll"]
