using GameHub.Api.Models;
using GameHub.Application.Common.Interfaces;
using GameHub.Application.DTOs.Games;
using GameHub.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace GameHub.Api.Controllers
{

    [ApiController]
    [Route("api/admin/games")]
    [Authorize(Roles = "Admin")]
    public class AdminGamesController : ControllerBase
    {
        private readonly IGameService _gameService;
        private readonly IFileStorageService _storage;
        private readonly IOutputCacheStore _outputCache;

        public AdminGamesController(IGameService gameService, IFileStorageService storage, IOutputCacheStore outputCache)
        {
            _gameService = gameService;
            _storage = storage;
            _outputCache = outputCache;
        }

        // ponytail: tag "games" matches [OutputCache(Tags = ...)] on the public
        // Games GETs — writes drop those entries so the storefront shows them now.
        private ValueTask InvalidateCatalogAsync() =>
            _outputCache.EvictByTagAsync("games", HttpContext.RequestAborted);

        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> CreateGame([FromForm] CreateGameFormModel model)
        {
            List<string> imageUrls = new();
            if (model.ImageFiles != null && model.ImageFiles.Count > 0)
            {
                try
                {
                    var uploadTasks = model.ImageFiles.Select(f => _storage.UploadImageAsync(f));
                    var results = await Task.WhenAll(uploadTasks);
                    imageUrls.AddRange(results);
                }
                catch (Exception ex)
                {
                    return StatusCode(502, new { error = "Image upload failed", message = ex.Message });
                }
            }

            string trailer = "";
            if (model.TrailerFile != null)
            {
                try
                {
                    trailer = await _storage.UploadVideoAsync(model.TrailerFile);
                }
                catch (Exception ex)
                {
                    return StatusCode(502, new { error = "Trailer upload failed", message = ex.Message });
                }
            }

            var request = new CreateGameRequest
            {
                Name = model.Name,
                Genre = model.Genre,
                Platform = model.Platform,
                Price = model.Price,
                Rating = model.Rating,
                InStock = model.InStock,
                Trailer = trailer,
                Image = imageUrls,
                Description = model.Description
            };

            var game = await _gameService.CreateGameAsync(request);
            await InvalidateCatalogAsync();
            return CreatedAtAction(nameof(GetGame), new { id = game.Id }, game);
        }

        [HttpPut("{id}")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> UpdateGame(int id, [FromForm] CreateGameFormModel model)
        {
            var imageUrls = new List<string>();

            // Keep existing images that weren't replaced
            if (model.ExistingImages != null)
            {
                imageUrls.AddRange(model.ExistingImages);
            }

            // Upload new images in parallel
            if (model.ImageFiles != null && model.ImageFiles.Count > 0)
            {
                try
                {
                    var uploadTasks = model.ImageFiles.Select(f => _storage.UploadImageAsync(f));
                    var results = await Task.WhenAll(uploadTasks);
                    imageUrls.AddRange(results);
                }
                catch (Exception ex)
                {
                    return StatusCode(502, new { error = "Image upload failed", message = ex.Message });
                }
            }

            // Use existing trailer URL if no new file was uploaded
            string trailer = model.ExistingTrailer ?? "";
            if (model.TrailerFile != null)
            {
                try
                {
                    trailer = await _storage.UploadVideoAsync(model.TrailerFile);
                }
                catch (Exception ex)
                {
                    return StatusCode(502, new { error = "Trailer upload failed", message = ex.Message });
                }
            }

            var request = new UpdateGameRequest
            {
                Name = model.Name,
                Genre = model.Genre,
                Platform = model.Platform,
                Price = model.Price,
                Rating = model.Rating,
                InStock = model.InStock,
                Trailer = trailer,
                Image = imageUrls,
                Description = model.Description
            };

            var game = await _gameService.UpdateGameAsync(id, request);
            await InvalidateCatalogAsync();
            return Ok(game);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetGame(int id)
        {
            var game = await _gameService.GetByIdAsync(id);
            return Ok(game);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteGame(int id)
        {
            await _gameService.DeleteGameAsync(id);
            await InvalidateCatalogAsync();
            return NoContent();
        }
    }
}