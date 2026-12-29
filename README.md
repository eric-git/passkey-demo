# Passkey Demo

An Express frontend and .NET 10 API demonstrating password and passkey sign-in, with custom passkey persistence in SQL Server.

## Database

Example connection string using Windows Authentication:

```text
Server=localhost;Database=utopia;User Id=passkey_app;Password=P@$$w0rd123!;TrustServerCertificate=True
```

> The supplied README used SQL authentication instead. Use the connection string configured for your environment. Avoid committing real database passwords to source control.

The EF Core model maps only:

- `AspNetUsers`
- `AspNetUserPasskeys`, with flat credential columns rather than a JSON `Data` column

EF Core also maintains `__EFMigrationsHistory`. No role, claim, login or token tables are mapped.

### 1. First-time database setup

From the `PasskeyDb` directory:

1. If no migration exists yet, create the initial migration:

   ```powershell
   dotnet ef migrations add InitialMinimalIdentity
   ```

2. Generate a reviewable SQL script:

   ```powershell
   dotnet ef migrations script -o ./scripts/schema.sql
   ```

3. Review `scripts/schema.sql`, then apply the migration:

   ```powershell
   dotnet ef database update
   ```

If the initial migration is already included in the project, **skip step 1**. The database update applies migrations that have not yet been recorded in `__EFMigrationsHistory`.

### 2. After changing the EF Core model

From the `PasskeyDb` directory:

1. Create a migration with a descriptive, unique name:

   ```powershell
   dotnet ef migrations add UpdatePasskeySchema
   ```

2. Generate an idempotent SQL script for review:

   ```powershell
   dotnet ef migrations script --idempotent -o ./scripts/schema.sql
   ```

3. Back up important data, review the migration and SQL, then apply pending migrations:

   ```powershell
   dotnet ef database update
   ```

> Generating `schema.sql` does **not** execute it. `dotnet ef database update` applies the migrations directly. Do not also execute the generated script against the same database unless you specifically intend to manage deployment through SQL scripts.

### 3. When the model has not changed

Do not create a new migration. To apply any existing pending migrations:

```powershell
dotnet ef database update
```

### Useful EF Core commands

Run from `PasskeyDb`:

| Task                            | Command                                                            |
| ------------------------------- | ------------------------------------------------------------------ |
| List migrations                 | `dotnet ef migrations list`                                        |
| Check for model changes         | `dotnet ef migrations has-pending-model-changes`                   |
| Remove last unapplied migration | `dotnet ef migrations remove`                                      |
| Apply pending migrations        | `dotnet ef database update`                                        |
| Generate full SQL script        | `dotnet ef migrations script -o ./scripts/schema.sql`              |
| Generate idempotent SQL script  | `dotnet ef migrations script --idempotent -o ./scripts/schema.sql` |

If the EF CLI is missing, install it with `dotnet tool install --global dotnet-ef`; if already installed, update it with `dotnet tool update --global dotnet-ef`. Keep its major version compatible with your EF Core packages.

Do not mix unrelated old migrations into this project, and do not delete migrations already applied to a shared database.

## SSL Certificate

Run the following command in a Command Prompt from `certs`, if SSL certificate needs to be replaced:

```cmd
openssl req ^
  -x509 ^
  -newkey rsa:2048 ^
  -sha256 ^
  -nodes ^
  -days 365 ^
  -keyout passkey.io-key.pem ^
  -out passkey.io.pem ^
  -subj "/CN=*.passkey.io" ^
  -addext "subjectAltName=DNS:*.passkey.io,DNS:passkey.io" ^
  -addext "basicConstraints=critical,CA:FALSE" ^
  -addext "extendedKeyUsage=serverAuth"
```

## Run the application

### API

From `PasskeyApi`:

```powershell
dotnet run
```

### Express frontend

From `PasskeyWeb`:

```powershell
npm install
npm start
```

Open <https://web.passkey.io:9443>.

Demo credentials, if unchanged in your local seed configuration:

- Username: `passkey-demo-user`
- Password: `Demo@1234!`

## Features

- Password login and passkey login
- Dashboard and passkey enrolment prompt
- List, add and delete multiple passkeys
- Custom passkey store with individual SQL credential columns, without the default Identity passkey JSON entity

## Limitations

This is a development demo and has not been validated against your local .NET SDK and SQL Server. Before production use, review HTTPS, CSRF protection, rate limiting, account recovery, secrets management and dependency updates.
