FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
WORKDIR /app
ENV TZ=UTC DOTNET_ENVIRONMENT=Development ASPNETCORE_ENVIRONMENT=Development
FROM runtime AS migrate
COPY artifacts/dev/init/ .
COPY database/mysql/ database/mysql/
USER app
ENTRYPOINT ["dotnet","Hwjy.Init.dll"]
FROM runtime AS host
COPY artifacts/dev/api/ .
COPY deploy/dev/start.sh /start.sh
RUN mkdir -p /logs /app/wwwroot/upload /app/Upload && chown -R app:app /logs /app/wwwroot /app/Upload
USER app
ENTRYPOINT ["bash","/start.sh"]
