using GameHub.Application.Common.Models;
using GameHub.Application.Resources;
using GameHub.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace GameHubApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class GamesController : ControllerBase
    {
        private readonly IGameService _gameService;
        private readonly GameHub.Application.Queries.GetGames.IGetGamesQueryHandler _getGamesHandler;

        public GamesController(IGameService gameService, GameHub.Application.Queries.GetGames.IGetGamesQueryHandler getGamesHandler)
        {
            _gameService = gameService;
            _getGamesHandler = getGamesHandler;
        }
        // Catalog: 5-min server cache; varies by every query key (page/search/sort).
        // Tag "games" lets AdminGamesController invalidate on writes.
        [OutputCache(Duration = 300, VaryByQueryKeys = new[] { "*" }, Tags = new[] { "games" })]
        [HttpGet]
        public async Task<IActionResult> GetGames([FromQuery] QueryParameters query)
        {
            var qParams = query ?? new QueryParameters();

            // Map underscored keys that don't map automatically to properties
            if (Request.Query.TryGetValue("_sort", out var s)) qParams.SortBy = s.ToString();
            if (Request.Query.TryGetValue("_order", out var o)) qParams.SortOrder = o.ToString();
            if (Request.Query.TryGetValue("q", out var qq)) qParams.Search = qq.ToString();
            if (Request.Query.TryGetValue("_page", out var p) && int.TryParse(p, out var pi)) qParams.Page = pi;
            if (Request.Query.TryGetValue("_limit", out var l) && int.TryParse(l, out var li)) qParams.PageSize = li;

            qParams.Page = Math.Max(1, qParams.Page);
            qParams.PageSize = Math.Clamp(qParams.PageSize, 1, 100);

            var response = await _getGamesHandler.HandleAsync(qParams);

            var statusCode = response.StatusCode > 0 ? response.StatusCode : StatusCodes.Status200OK;

            Response.Headers["X-Total-Count"] = response.Data?.TotalCount.ToString() ?? "0";

            return StatusCode(statusCode, response);
        }
        // Detail: id is part of the route path, so the cache key varies by id.
        [OutputCache(Duration = 300, Tags = new[] { "games" })]
        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var game = await _gameService.GetByIdAsync(id);
            if (game == null) return NotFound(new { message = ExceptionMessages.GameNotFound });
            return Ok(game);
        }
    }
}
