using SaraCdn.Configuration;
using SaraCdn.Endpoints;
using SaraCdn.ImageTokens;
using SaraCdn.Proxy;
using SaraCdn.Swagger;
using SaraCdn.WebpConversion;

// All settings come from ONE .env file next to the app (exactly one block uncommented, like the app's .env).
// It decides the environment too, so IIS's default "Production" can't override it.
var envFileValues = EnvFileReader.Read();

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    EnvironmentName = envFileValues["ENVIRONMENT"],
});

builder.AddCdnConfiguration(envFileValues);

builder.Services
    .AddImageTokens()
    .AddWebpConversion()
    .AddOriginForwarder()
    .AddCdnSwagger(builder.Configuration);

var app = builder.Build();

app.LogActiveEnvBlock(envFileValues);
app.UseCdnSwagger();

app.MapHealthEndpoints();
app.MapTokenEndpoints();
app.MapImageEndpoints();

app.Run();
