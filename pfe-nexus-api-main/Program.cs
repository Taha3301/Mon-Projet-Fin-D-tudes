using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using PfeNexusApi.Data;
using PfeNexusApi.Services;
using PfeNexusApi.Middleware;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.FileProviders;
using System.IO;
using PfeNexusApi.Models;
using PfeNexusApi.Hubs;

var builder = WebApplication.CreateBuilder(args);

// 🔇 Disable EF Core and other info/debug logs
builder.Logging.ClearProviders();
builder.Logging.SetMinimumLevel(LogLevel.Warning);

Console.WriteLine("👉 ConnectionString: " + builder.Configuration.GetConnectionString("DefaultConnection"));

var configuration = builder.Configuration;

// ✅ Configure PostgreSQL
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<ApiKeyService>();

builder.Services.AddScoped<EmailService>();

builder.Services.AddScoped<IFactureService, FactureService>();

// Register the invoice generator service using the interface
builder.Services.AddScoped<IInvoiceGeneratorService, PdfInvoiceGeneratorService>();

// Add these lines where other services are being registered:
builder.Services.AddScoped<IDevisService, DevisService>();
builder.Services.AddScoped<IDevisPdfGeneratorService, DevisPdfGeneratorService>();

// Register notification service
builder.Services.AddScoped<NotificationService>();

// ✅ Add SignalR with detailed logging
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = true;
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
    options.HandshakeTimeout = TimeSpan.FromSeconds(15);
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.MaximumReceiveMessageSize = 102400; // 100 KB
});
//Console.WriteLine("SignalR configured with detailed errors and custom timeouts");

// ✅ Add Authentication with a default scheme
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = "ApiKey";
    options.DefaultChallengeScheme = "ApiKey";
    options.DefaultScheme = "ApiKey";
})
.AddScheme<AuthenticationSchemeOptions, ApiKeyAuthHandler>("ApiKey", options => { });

// ✅ Add Authorization
builder.Services.AddAuthorization();

// ✅ Enable CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAllOrigins", policy =>
    {
        policy
            .SetIsOriginAllowed(_ => true) // Allow any origin in development
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials();
    });
    
    //Console.WriteLine("CORS policy configured to allow all origins in development");
});

// ✅ Add Controllers & Swagger
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.Preserve;
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true; // << 🔥 add this line
        options.JsonSerializerOptions.WriteIndented = true;
    });


//Console.WriteLine("Controllers registered with case-insensitive JSON property binding and cycle-ignoring reference handling enabled");

// ✅ Configure routing to support lowercase URLs and improve route debugging
builder.Services.AddRouting(options => 
{
    options.LowercaseUrls = true;
    options.LowercaseQueryStrings = true;
});
Console.WriteLine("Routing configured to use lowercase URLs and query strings");

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "PfeNexusApi", Version = "v1" });

    // ✅ Add API Key authentication to Swagger
    c.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
    {
        Description = "API Key authentication using the X-API-KEY header",
        Name = "X-API-KEY",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "ApiKey"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "ApiKey" }
            },
            new string[] {}
        }
    });
});

// ✅ Register HttpContextAccessor
builder.Services.AddHttpContextAccessor();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "PfeNexus API v1");
        c.RoutePrefix = "swagger";
        c.ConfigObject.AdditionalItems["persistAuthorization"] = true;
    });
}

// Use CORS before other middleware
app.UseCors("AllowAllOrigins");
//Console.WriteLine("CORS middleware enabled");

app.UseRouting();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// Move the SignalR hub mapping after UseRouting and before UseEndpoints
app.MapHub<ChatHub>("/chatHub");
//Console.WriteLine("SignalR hub mapped to /chatHub");

// ✅ Serve Static Files (Enable Image Access from `/uploads`)
var uploadsPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads");
if (!Directory.Exists(uploadsPath))
{
    Directory.CreateDirectory(uploadsPath);
}

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsPath),
    RequestPath = "/uploads"
});

// ✅ Log Cloudinary Keys (DO NOT LOG SECRETS)
//Console.WriteLine("🔑 Cloudinary API Key: " + (string.IsNullOrEmpty(configuration["Cloudinary:ApiKey"]) ? "❌ MISSING" : "✅ Present"));

// ✅ Enable Middleware Logging
app.Use(async (context, next) =>
{
    // Log all incoming requests
    //Console.WriteLine($"Request: {context.Request.Method} {context.Request.Path}");
    //Console.WriteLine($"Route Values: {string.Join(", ", context.Request.RouteValues.Select(rv => $"{rv.Key}={rv.Value}"))}");
    
    // Log request headers
   // Console.WriteLine("Headers:");
    foreach (var header in context.Request.Headers)
    {
        if (header.Key.StartsWith("X-"))
        {
            //Console.WriteLine($"  {header.Key}: {(header.Key == "X-API-KEY" ? header.Value.ToString().Substring(0, Math.Min(5, header.Value.ToString().Length)) + "..." : header.Value)}");
        }
        else
        {
            //Console.WriteLine($"  {header.Key}: {header.Value}");
        }
    }
    
    // Log request body for POST/PUT requests
    if ((context.Request.Method == "POST" || context.Request.Method == "PUT") && 
        context.Request.ContentType != null && 
        context.Request.ContentType.Contains("application/json") &&
        context.Request.ContentLength > 0)
    {
        try
        {
            context.Request.EnableBuffering();
            using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
           // Console.WriteLine($"Request Body: {body}");
            context.Request.Body.Position = 0;
        }
        catch (Exception ex)
        {
           // Console.WriteLine($"Error reading request body: {ex.Message}");
        }
    }
    
    await next.Invoke();
    
    // Log the response status code
    //Console.WriteLine($"Response: {context.Response.StatusCode} for {context.Request.Method} {context.Request.Path}");
});

// ✅ Map Controllers
app.MapControllers();

// ✅ Run the Application
app.Run();