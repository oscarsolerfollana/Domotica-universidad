using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Services
{
    public class ScenesService
    {
        private readonly AppDbContext _db;

        public ScenesService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<List<SceneDto>> GetAllAsync()
        {
            var scenes = await _db.Scenes.OrderBy(s => s.Name).ToListAsync();
            return scenes.Select(ToDto).ToList();
        }

        public async Task<SceneDto?> GetByIdAsync(Guid id)
        {
            var scene = await _db.Scenes.FindAsync(id);
            return scene == null ? null : ToDto(scene);
        }

        public async Task<SceneDto> CreateAsync(SaveSceneRequest request)
        {
            var scene = new Scene
            {
                Id   = Guid.NewGuid(),
                Name = request.Name
            };
            _db.Scenes.Add(scene);
            await _db.SaveChangesAsync();
            return ToDto(scene);
        }

        public async Task<SceneDto?> UpdateAsync(Guid id, SaveSceneRequest request)
        {
            var scene = await _db.Scenes.FindAsync(id);
            if (scene == null) return null;
            scene.Name = request.Name;
            await _db.SaveChangesAsync();
            return ToDto(scene);
        }

        public async Task<bool> DeleteAsync(Guid id)
        {
            var scene = await _db.Scenes.FindAsync(id);
            if (scene == null) return false;
            _db.Scenes.Remove(scene);
            await _db.SaveChangesAsync();
            return true;
        }

        private static SceneDto ToDto(Scene s) => new() { Id = s.Id, Name = s.Name };
    }
}
