using CO4029_BE.Application;
using CO4029_BE.Infrastructure;
using CO4029_BE.API.Contracts.Examples;
using CO4029_BE.API.RateLimiting;
using Microsoft.OpenApi.Models;
using Supabase;

var builder = WebApplication.CreateBuilder(args);

// ----------------------------
// 1. Add Services from Layers
// ----------------------------
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration);
builder.Services.AddClientIpForwarding();
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddCors(options =>
{
    options.AddPolicy("ConfiguredCors", policy =>
    {
        var allowedOrigins = builder.Configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? [];

        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins);
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.AllowAnyOrigin();
        }

        policy.AllowAnyHeader().AllowAnyMethod();
    });

});

// ----------------------------
// 2. Add Controllers & Swagger
// ----------------------------
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "API", Version = "v1" });
    options.SchemaFilter<ExampleSchemaFilter>();
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Please enter token",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header
    });
    
    options.OperationFilter<SecurityRequirementsOperationFilter>();
});


var app = builder.Build();

// ----------------------------
// 3. Middleware
// ----------------------------
// First, so everything after it (the rate limiter in particular) sees the real client IP.
app.UseForwardedHeaders();
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "My API V1");
    c.RoutePrefix = string.Empty; // Để Swagger là trang mặc định khi vào link web
});

if (!app.Environment.IsDevelopment()) 
{
    app.UseHttpsRedirection();
}
app.UseCors("ConfiguredCors");
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.Run();

// Exposes the entry point to WebApplicationFactory in the xUnit project.
public partial class Program { }
