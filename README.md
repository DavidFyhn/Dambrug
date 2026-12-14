# Dambrug

We made Dambrug for our 5th semester exam at EASV. The idea is to give a fish farm one place to see how many fish are in each pond, how much they weigh and how much to feed them.

You can log in, add ponds and edit the ponds for your own farm. Dambrug uses the biomass, fish size, water temperature and feed type to suggest a daily feed amount. It also shows how much the fish are expected to grow.

## Technology Stack

- Server: C#, ASP.NET Core Web API (.NET 9) and PostgreSQL on Neon
- Client: React, TypeScript and Vite

## Run the project locally

You'll need the .NET 10 SDK (10.0.400 or a newer 10.0 release) and Node.js 22.12 or newer.

Copy `Server/Api/appsettings.Local.example.json` to `Server/Api/appsettings.Local.json` and set `ConnectionStrings:Dambrug` to your PostgreSQL connection string. The local file is ignored by Git. Use a database with the Dambrug tables already set up. SQL updates are in `Server/DataAccess/Migrations`.

From the project folder, start the API:

```powershell
dotnet run --project Server/Api
```

Open another terminal in the project folder and start the client:

```powershell
cd Client
npm install
npm run dev
```

Open [localhost:5173](http://localhost:5173) and log in with an existing farm account. The API runs on port 5211.

To set a new password for an existing account, run this from the project folder and replace `EMAIL` with that account's email. This changes the password in the database you configured above.

```powershell
dotnet run --project Server/Api -- set-password EMAIL
```

## Tests

Run `dotnet test Server/Server.sln` from the project folder. To check the client build, run `npm run build` from `Client`.
