# Boat Registry Azure Function

## Project Overview
This project is an Azure Function API for managing a boat registry. It provides secure endpoints for adding, updating, listing, validating, and deleting boats. The API uses Azure SQL for persistent storage, Azure Key Vault for API key management, and supports automated validation logic for boat records.

## Setup Instructions

1. **Clone the repository**
2. **Configure Azure resources:**
   - Azure SQL Database (with the Boats table)
   - Azure Key Vault (store your API key)
   - Azure Function App (deploy the code)
3. **Set environment variables:**
   - Add your SQL connection string and Key Vault details to `local.settings.json` for local development.
4. **Build and deploy:**
   - Run `dotnet build` to build the project.
   - Run `func start` to test locally.
   - Deploy using VS Code, Visual Studio, or `func azure functionapp publish <appname>`.

## API Reference

### Add Boat
**POST /api/boats**
Request body:
```json
{
  "make": "OldBoatCo",
  "model": "Classic",
  "hin": "12345",
  "year": 1995,
  "description": "Restoration project: classic 1990s wooden boat, needs repairs and HIN correction.",
  "sizeFt": 18.5,
  "horsePower": 60
}
```
Response:
```json
{
  "message": "Created",
  "boat": { ... },
  "link": "/api/boats/12345"
}
```

### Edit Boat
**PUT /api/boats/{hin}**
Request body:
```json
{
  "make": "OldBoatCo",
  "model": "Classic Deluxe",
  "hin": "12345",
  "year": 1995,
  "description": "Updated description.",
  "sizeFt": 19.0,
  "horsePower": 65
}
```
Response:
```json
{
  "message": "Updated",
  "boat": { ... },
  "link": "/api/boats/12345"
}
```

### Delete Boat
**DELETE /api/boats/{hin}**
Response:
```json
{
  "message": "Deleted",
  "link": "/api/boats/12345"
}
```

### List Boats
**GET /api/boats**
Response:
```json
[
  {
    "make": "OldBoatCo",
    "model": "Classic",
    "hin": "12345",
    "year": 1995,
    "description": "Restoration project: classic 1990s wooden boat, needs repairs and HIN correction.",
    "sizeFt": 18.5,
    "horsePower": 60,
    "link": "/api/boats/12345"
  }
]
```

### Validate Boats
**PATCH /api/boats/validate**
Triggers validation logic for all boats:
- Flags `InvalidHIN` as true if HIN is not exactly 10 characters.
- Flags `NeedsWorkDone` as true if year is older than 2000.
Response:
```json
{
  "updatedCount": 1,
  "timestamp": "2025-12-03T19:08:01.769Z"
}
```

### Security
All endpoints require an API key in the header:
```
x-api-key: <your-api-key>
```

---
For more details, see the source code and comments in `HttpTrigger1.cs` and `BoatDbContext.cs`.