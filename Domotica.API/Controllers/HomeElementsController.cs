using Microsoft.AspNetCore.Authorization;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Mvc;

namespace Domotica.API.Controllers
{
    [ApiController]
    [Route("api/home-elements")]
    public class HomeElementsController : ControllerBase
    {
        private readonly HomeElementsService _service;

        public HomeElementsController(HomeElementsService service)
        {
            _service = service;
        }

        // GET api/home-elements
        [HttpGet]
        public async Task<ActionResult<List<HomeElementDto>>> GetAll()
        {
            var result = await _service.GetAllAsync();
            var allBindings = result.SelectMany(e => e.Bindings).ToList();
            await _service.EnrichWritableAsync(allBindings);
            return Ok(result);
        }

        // GET api/home-elements/{id}
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<HomeElementDto>> GetById(Guid id)
        {
            var result = await _service.GetByIdAsync(id);
            if (result == null) return NotFound();
            await _service.EnrichWritableAsync(result.Bindings);
            return Ok(result);
        }

        // POST api/home-elements
        [Authorize(Roles = Roles.Administrador)]
        [HttpPost]
        public async Task<ActionResult<HomeElementDto>> Create([FromBody] SaveHomeElementRequest request)
        {
            var result = await _service.CreateAsync(request);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }

        // PUT api/home-elements/{id}
        [Authorize(Roles = Roles.Administrador)]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<HomeElementDto>> Update(Guid id, [FromBody] SaveHomeElementRequest request)
        {
            var result = await _service.UpdateAsync(id, request);
            if (result == null) return NotFound();
            return Ok(result);
        }

        // DELETE api/home-elements/{id}
        [Authorize(Roles = Roles.Administrador)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var ok = await _service.DeleteAsync(id);
            if (!ok) return NotFound();
            return NoContent();
        }
    }
}
