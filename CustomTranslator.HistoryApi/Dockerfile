FROM mcr.microsoft.com/dotnet/aspnet:10.0

ENV TZ=Asia/Shanghai \
    ASPNETCORE_URLS=http://+:8090

RUN apt-get update && apt-get install -y --no-install-recommends \
        fonts-noto-cjk \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY publish/ ./
RUN mkdir -p /app/data/quizzes

EXPOSE 8090
ENTRYPOINT ["dotnet", "CustomTranslator.HistoryApi.dll"]
