# Build stage
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build-env
WORKDIR /app
COPY Domotica.Shared/ Domotica.Shared/
COPY Domotica.Frontend/ Domotica.Frontend/
WORKDIR /app/Domotica.Frontend
RUN dotnet publish -c Release -o output
FROM nginx:alpine
WORKDIR /var/www/web
COPY --from=build-env /app/Domotica.Frontend/output/wwwroot .
COPY Domotica.Frontend/nginx.conf /etc/nginx/nginx.conf
RUN sed -i 's/\r//' /etc/nginx/nginx.conf
EXPOSE 80