using System;

namespace Emberfront.Core
{
    [Serializable]
    public struct CommandResult
    {
        public bool Ok;
        public string Code;
        public string Message;

        public static CommandResult Success() => new CommandResult { Ok = true, Code = "OK", Message = string.Empty };

        public static CommandResult Fail(string code, string message = "") => new CommandResult
        {
            Ok = false,
            Code = code,
            Message = message ?? code
        };
    }

    public static class ErrorCodes
    {
        public const string NotOwner = "NOT_OWNER";
        public const string EntityNotFound = "ENTITY_NOT_FOUND";
        public const string EntityDead = "ENTITY_DEAD";
        public const string InvalidTarget = "INVALID_TARGET";
        public const string TargetNotVisible = "TARGET_NOT_VISIBLE";
        public const string InsufficientResources = "INSUFFICIENT_RESOURCES";
        public const string PopCapExceeded = "POP_CAP_EXCEEDED";
        public const string BuildingUnderConstruction = "BUILDING_UNDER_CONSTRUCTION";
        public const string MissingBuilding = "MISSING_BUILDING";
        public const string MissingPrerequisite = "MISSING_PREREQUISITE";
        public const string TechLocked = "TECH_LOCKED";
        public const string AgeTooLow = "AGE_TOO_LOW";
        public const string InvalidPosition = "INVALID_POSITION";
        public const string QueueFull = "QUEUE_FULL";
        public const string UnknownAction = "UNKNOWN_ACTION";
        public const string InvalidCount = "INVALID_COUNT";
        public const string InvalidZone = "INVALID_ZONE";
        public const string UnknownDefId = "UNKNOWN_DEF_ID";
        public const string NoWorker = "NO_WORKER";              // AI plan: BUILD but the player has no worker
        public const string NoPlacement = "NO_PLACEMENT";        // AI plan: no free spot / no prefab for the building
        public const string NoUnits = "NO_UNITS";                // AI plan: MOVE_GROUP but no matching own units
        public const string SchemaInvalid = "SCHEMA_INVALID";    // AI plan: violates action_plan.schema.json
        public const string AlreadyResearched = "ALREADY_RESEARCHED"; // AI plan: tech researched or already queued
        public const string RateLimited = "RATE_LIMITED";
        public const string MatchNotActive = "MATCH_NOT_ACTIVE";
        public const string InternalError = "INTERNAL_ERROR";
    }
}
