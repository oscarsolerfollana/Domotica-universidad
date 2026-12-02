using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.API.Services;
using Domotica.Shared.Models;

namespace Domotica.API.Controllers
{
    [Authorize(Roles = Roles.Administrador)]
    [ApiController]
    [Route("api/[controller]")]
    public class RulesController : ControllerBase
    {
        private readonly AppDbContext _dbContext;
        private readonly ILogger<RulesController> _logger;
        private readonly RuleEngineService _ruleEngine;

        public RulesController(AppDbContext dbContext, ILogger<RulesController> logger, RuleEngineService ruleEngine)
        {
            _dbContext   = dbContext;
            _logger      = logger;
            _ruleEngine  = ruleEngine;
        }

        /// <summary>
        /// Obtiene todas las reglas de automatización
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<IEnumerable<AutomationRuleDto>>> GetRules()
        {
            try
            {
                _logger.LogInformation("📋 Obteniendo reglas de automatización");

                var rules = await _dbContext.AutomationRules
                    .OrderBy(r => r.CreatedAt)
                    .ToListAsync();

                _logger.LogInformation("✅ Obtenidas {Count} reglas", rules.Count);

                var dtos = rules.Select(r => new AutomationRuleDto
                {
                    Id = r.Id,
                    Name = r.Name,
                    Condition = r.Condition,
                    Action = r.Action,
                    Enabled = r.Enabled,
                    BlueprintJson = r.BlueprintJson
                }).ToList();

                return Ok(dtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error obteniendo reglas");
                return StatusCode(500, new { error = "Error obteniendo reglas", details = ex.Message });
            }
        }

        /// <summary>
        /// Obtiene una regla por ID
        /// </summary>
        [HttpGet("{id}")]
        public async Task<ActionResult<AutomationRuleDto>> GetRule(Guid id)
        {
            try
            {
                var rule = await _dbContext.AutomationRules.FindAsync(id);

                if (rule == null)
                    return NotFound();

                var dto = new AutomationRuleDto
                {
                    Id = rule.Id,
                    Name = rule.Name,
                    Condition = rule.Condition,
                    Action = rule.Action,
                    Enabled = rule.Enabled,
                    BlueprintJson = rule.BlueprintJson
                };

                return Ok(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error obteniendo regla {RuleId}", id);
                return StatusCode(500, "Error obteniendo regla");
            }
        }

        /// <summary>
        /// Crea una nueva regla de automatización
        /// </summary>
        [HttpPost]
        public async Task<ActionResult<AutomationRuleDto>> CreateRule(AutomationRuleDto dto)
        {
            try
            {
                var rule = new AutomationRule
                {
                    Id = Guid.NewGuid(),
                    Name = dto.Name,
                    Condition = dto.Condition,
                    Action = dto.Action,
                    Enabled = dto.Enabled,
                    BlueprintJson = dto.BlueprintJson,
                    CreatedAt = DateTime.UtcNow
                };

                _dbContext.AutomationRules.Add(rule);
                await _dbContext.SaveChangesAsync();
                await _ruleEngine.NotifyRulesChangedAsync();

                _logger.LogInformation("✅ Regla creada: {RuleName} ({RuleId})", rule.Name, rule.Id);

                return CreatedAtAction(nameof(GetRule), new { id = rule.Id }, new AutomationRuleDto
                {
                    Id = rule.Id,
                    Name = rule.Name,
                    Condition = rule.Condition,
                    Action = rule.Action,
                    Enabled = rule.Enabled,
                    BlueprintJson = rule.BlueprintJson
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creando regla");
                return StatusCode(500, "Error creando regla");
            }
        }

        /// <summary>
        /// Actualiza una regla existente
        /// </summary>
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateRule(Guid id, AutomationRuleDto dto)
        {
            try
            {
                var rule = await _dbContext.AutomationRules.FindAsync(id);

                if (rule == null)
                    return NotFound();

                rule.Name = dto.Name;
                rule.Condition = dto.Condition;
                rule.Action = dto.Action;
                rule.Enabled = dto.Enabled;
                rule.BlueprintJson = dto.BlueprintJson;
                rule.UpdatedAt = DateTime.UtcNow;

                _dbContext.AutomationRules.Update(rule);
                await _dbContext.SaveChangesAsync();
                await _ruleEngine.NotifyRulesChangedAsync();

                _logger.LogInformation("✅ Regla actualizada: {RuleName} ({RuleId})", rule.Name, rule.Id);

                return Ok(new AutomationRuleDto
                {
                    Id = rule.Id,
                    Name = rule.Name,
                    Condition = rule.Condition,
                    Action = rule.Action,
                    Enabled = rule.Enabled,
                    BlueprintJson = rule.BlueprintJson
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error actualizando regla {RuleId}", id);
                return StatusCode(500, "Error actualizando regla");
            }
        }

        /// <summary>
        /// Elimina una regla
        /// </summary>
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteRule(Guid id)
        {
            try
            {
                var rule = await _dbContext.AutomationRules.FindAsync(id);

                if (rule == null)
                    return NotFound();

                _dbContext.AutomationRules.Remove(rule);
                await _dbContext.SaveChangesAsync();
                await _ruleEngine.NotifyRulesChangedAsync();

                _logger.LogInformation("✅ Regla eliminada: {RuleName} ({RuleId})", rule.Name, rule.Id);

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error eliminando regla {RuleId}", id);
                return StatusCode(500, "Error eliminando regla");
            }
        }
    }
}
