using Microsoft.AspNetCore.Mvc;
using System.Text;
using System.Text.Json;

namespace OpenRouterDemoApp.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ChatController : ControllerBase
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;

        public ChatController(IHttpClientFactory httpClientFactory, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
        }

        [HttpPost("send")]
        public async Task<IActionResult> SendMessage([FromBody] ChatRequest request)
        {
            try
            {
                var openRouterApiKey = _configuration["OpenRouter:ApiKey"];
                if (string.IsNullOrEmpty(openRouterApiKey))
                {
                    return BadRequest(new { error = "OpenRouter API key not configured" });
                }

                var client = _httpClientFactory.CreateClient();
                client.DefaultRequestHeaders.Add("Authorization", $"Bearer {openRouterApiKey}");
                client.DefaultRequestHeaders.Add("HTTP-Referer", "http://localhost");

                // Build messages array according to OpenRouter specification
                var messages = new List<object>();

                // Add system message if custom instructions are provided
                if (!string.IsNullOrWhiteSpace(request.CustomInstructions))
                {
                    messages.Add(new { role = "system", content = request.CustomInstructions });
                }

                // Build user message with text and PDF files
                var userContentList = new List<object>();

                // Add the text message
                userContentList.Add(new { type = "text", text = request.Message });

                // Add PDF files according to OpenRouter specification
                if (request.ProjectFiles != null && request.ProjectFiles.Count > 0)
                {
                    foreach (var file in request.ProjectFiles)
                    {
                        userContentList.Add(new
                        {
                            type = "file",
                            file = new
                            {
                                filename = file.Name,
                                file_data = file.Base64Data
                            }
                        });
                    }
                }

                // Add user message with content array
                messages.Add(new { role = "user", content = userContentList });

                var payload = new
                {
                    model = request.Model,
                    messages = messages,
                    temperature = request.Temperature
                };

                var jsonContent = JsonSerializer.Serialize(payload);
                var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("https://openrouter.ai/api/v1/chat/completions", content);
                var responseContent = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode((int)response.StatusCode, new { error = responseContent });
                }

                var result = JsonSerializer.Deserialize<JsonElement>(responseContent);
                var assistantMessage = result.GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString();

                return Ok(new { message = assistantMessage });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }

        [HttpGet("models")]
        public async Task<IActionResult> GetModels()
        {
            try
            {
                var modelsPath = Path.Combine(Directory.GetCurrentDirectory(), "open-router-models.json");
                if (!System.IO.File.Exists(modelsPath))
                {
                    return NotFound(new { error = "Models file not found" });
                }

                var modelsJson = await System.IO.File.ReadAllTextAsync(modelsPath);
                var modelsData = JsonSerializer.Deserialize<JsonElement>(modelsJson);
                
                return Ok(modelsData.GetProperty("data"));
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }
    }

    public class ChatRequest
    {
        public string Model { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public double Temperature { get; set; } = 0.7;
        public string? CustomInstructions { get; set; }
        public List<ProjectFile>? ProjectFiles { get; set; }
    }

    public class ProjectFile
    {
        public string Name { get; set; } = string.Empty;
        public string Base64Data { get; set; } = string.Empty;
    }
}
