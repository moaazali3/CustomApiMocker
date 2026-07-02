using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace MochApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class MockController : Controller
    {
        private readonly IMemoryCache _cache;
        public MockController(IMemoryCache cache)
        {

            _cache = cache;
        }

        [HttpPut]
        public IActionResult CreateMock([FromBody] object payload)
        {
            string mockid = Guid.NewGuid().ToString("N").Substring(0, 8);
            var cacheOption = new MemoryCacheEntryOptions().SetAbsoluteExpiration(TimeSpan.FromHours(24));
            _cache.Set(mockid, payload, cacheOption);
            var mockUrl = $"{Request.Scheme}://{Request.Host}/api/mock/{mockid}";
            return Ok(new { mockId = mockid, url = mockUrl, expires_in = "24 Hours" });

        }
        [HttpGet("{id}")]
        public async Task<IActionResult> GetMock(string id, [FromQuery] int status = 200, [FromQuery] int delay = 0)
        {
            if (!_cache.TryGetValue(id, out object payload))
            {
                return NotFound(new { error = "Mock ID not found or expired." });
            }


            if (delay > 0)
            {
                await Task.Delay(delay);
            }


            return StatusCode(status, payload);

        }
    }
}
