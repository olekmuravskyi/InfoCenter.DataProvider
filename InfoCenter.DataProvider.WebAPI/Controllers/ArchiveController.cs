using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.DataProvider.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace InfoCenter.DataProvider.WebAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ArchiveController : ControllerBase
    {
        private readonly IDataProviderService _dataProviderService;
        private readonly ILogger<ArchiveController> _logger;

        public ArchiveController(IDataProviderService dataProviderService, ILogger<ArchiveController> logger)
        {
            _dataProviderService = dataProviderService;
            _logger = logger;
        }

        /// <summary>
        /// Remove execution (archive or delete)
        /// </summary>
        /// <param name="sessionToken">Session token from header</param>
        /// <param name="execId">Execution ID</param>
        /// <param name="removeType">Remove type (Archive or Delete)</param>
        /// <returns>Empty response</returns>
        [HttpPost("remove-execution")]
        public async Task<IActionResult> RemoveExecution(
            [FromHeader] string sessionToken,
            [FromBody] int execId,
            [FromQuery] RemoveType removeType = RemoveType.Archive)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sessionToken))
                    return BadRequest("Session token is required.");

                if (execId <= 0)
                    return BadRequest("Valid execution ID is required.");

                var sessionContextDTO = new SessionContextDTO
                {
                    SessionToken = sessionToken
                };

                await _dataProviderService.RemoveExecutionAsync(sessionContextDTO, execId, removeType);

                var message = removeType == RemoveType.Archive
                    ? "Execution moved to archive successfully"
                    : "Execution deleted successfully";

                return Ok(new { success = true, message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing execution {ExecId} with type {RemoveType}", execId, removeType);
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        /// <summary>
        /// Restore execution from archive
        /// </summary>
        /// <param name="sessionToken">Session token from header</param>
        /// <param name="execId">Execution ID to restore</param>
        /// <param name="restoreName">Optional name for the restored execution</param>
        /// <returns>Response indicating success</returns>
        [HttpPost("restore-execution")]
        public async Task<IActionResult> RestoreExecution(
            [FromHeader] string sessionToken,
            [FromBody] int execId,
            [FromQuery] string? restoreName = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sessionToken))
                    return BadRequest("Session token is required.");

                if (execId <= 0)
                    return BadRequest("Valid execution ID is required.");

                var sessionContextDTO = new SessionContextDTO
                {
                    SessionToken = sessionToken
                };

                await _dataProviderService.RestoreExecutionAsync(sessionContextDTO, execId, restoreName);

                return Ok(new { success = true, message = "Execution restored successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error restoring execution {ExecId}", execId);
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        /// <summary>
        /// Rename execution
        /// </summary>
        /// <param name="sessionToken">Session token from header</param>
        /// <param name="execId">Execution ID to rename</param>
        /// <param name="newName">New name for the execution</param>
        /// <returns>Response with execId and actual name</returns>
        [HttpPost("rename-execution")]
        public async Task<IActionResult> RenameExecution(
            [FromHeader] string sessionToken,
            [FromQuery] int execId,
            [FromQuery] string newName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sessionToken))
                    return BadRequest("Session token is required.");

                if (execId <= 0)
                    return BadRequest("Valid execution ID is required.");

                if (string.IsNullOrWhiteSpace(newName))
                    return BadRequest("New name is required.");

                var sessionContextDTO = new SessionContextDTO
                {
                    SessionToken = sessionToken
                };

                var actualName = await _dataProviderService.RenameExecutionAsync(sessionContextDTO, execId, newName);

                return Ok(new
                {
                    success = true,
                    execId = execId,
                    actualName = actualName,
                    message = "Execution renamed successfully"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error renaming execution {ExecId}", execId);
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        /// <summary>
        /// Get all archived items for the session
        /// </summary>
        /// <param name="sessionToken">Session token</param>
        /// <returns>List of archived items</returns>
        [HttpGet("items")]
        public async Task<IActionResult> GetArchivedItems([FromHeader] string sessionToken)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sessionToken))
                    return BadRequest("Session token is required.");

                var sessionContextDTO = new SessionContextDTO
                {
                    SessionToken = sessionToken
                };

                var result = await _dataProviderService.GetArchivedItemsAsync(sessionContextDTO);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting archived items");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        /// <summary>
        /// Remove query
        /// </summary>
        /// <param name="sessionToken">Session token from header</param>
        /// <param name="queryId">Query ID to remove</param>
        /// <returns>Empty response</returns>
        [HttpPost("remove-query")]
        public async Task<IActionResult> RemoveQuery(
            [FromHeader] string sessionToken,
            [FromQuery] int queryId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sessionToken))
                    return BadRequest("Session token is required.");

                if (queryId <= 0)
                    return BadRequest("Valid query ID is required.");

                var sessionContextDTO = new SessionContextDTO
                {
                    SessionToken = sessionToken
                };

                await _dataProviderService.RemoveQueryAsync(sessionContextDTO, queryId);

                return Ok(new { success = true, message = "Query removed successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing query {QueryId}", queryId);
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }
    }
}