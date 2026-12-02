using Microsoft.AspNetCore.Authorization;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Mvc;

namespace Domotica.API.Controllers
{
    [ApiController]
    [Route("api/scenes")]
    public class ScenesController : ControllerBase
    {
        private readonly ScenesService _service;

        public ScenesController(ScenesService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<ActionResult<List<SceneDto>>> GetAll()
        {
            return Ok(await _service.GetAllAsync());
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<SceneDto>> GetById(Guid id)
        {
            var result = await _service.GetByIdAsync(id);
            if (result == null) return NotFound();
            return Ok(result);
        }

        [Authorize(Roles = Roles.Administrador)]
        [HttpPost]
        public async Task<ActionResult<SceneDto>> Create([FromBody] SaveSceneRequest request)
        {
            var result = await _service.CreateAsync(request);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }

        [Authorize(Roles = Roles.Administrador)]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<SceneDto>> Update(Guid id, [FromBody] SaveSceneRequest request)
        {
            var result = await _service.UpdateAsync(id, request);
            if (result == null) return NotFound();
            return Ok(result);
        }

        [Authorize(Roles = Roles.Administrador)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var deleted = await _service.DeleteAsync(id);
            if (!deleted) return NotFound();
            return NoContent();
        }
    }
}
