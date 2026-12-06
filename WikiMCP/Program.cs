// This MCP server will allow an AI agent to quickly query wikipedia for answers

using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace WikiMCPServer
{
    class Program
    {
        static async Task Main(string[] args)
        {
            // Create a temporary logger for early initialization
            using var loggerFactory = LoggerFactory.Create(builder =>
                builder.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Information));
            var tempLogger = loggerFactory.CreateLogger<Program>();

            var builder = Host.CreateApplicationBuilder(args);

            // Configure logging for MCP integration - ensure all logs go to stderr
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Trace; // All logs to stderr
            });

            // Register services
            builder.Services.AddSingleton<HttpClient>(sp =>
            {
                var httpClient = new HttpClient();
                httpClient.BaseAddress = new Uri("https://en.wikipedia.org/w/api.php");
                return httpClient;
            });

            builder.Services.AddMemoryCache();

            // Configure MCP server - register tools from the assembly
            try
            {
                var mcpBuilder = builder.Services
                    .AddMcpServer()
                    .WithStdioServerTransport()
                    .WithToolsFromAssembly();

                var host = builder.Build();

                var logger = host.Services.GetRequiredService<ILogger<Program>>();
                logger.LogInformation("Starting Wikipedia MCP Server...");

                await host.RunAsync();
            }
            catch (Exception ex)
            {
                tempLogger.LogError(ex, "Failed to start MCP server: {Message}", ex.Message);
                Environment.Exit(1);
            }
        }
    }
}
