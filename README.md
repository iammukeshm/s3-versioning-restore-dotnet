# S3 Versioning Demo - .NET 10

A .NET 10 minimal API demonstrating S3 versioning: upload files, list versions, restore previous versions, recover deleted files, and permanently delete versions.

## Article

Full tutorial: [S3 Versioning in .NET - Protect Against Accidental Deletes and Recover Any File Version](https://codewithmukesh.com/blog/s3-versioning-restore-dotnet/)

## Prerequisites

- .NET 10 SDK
- AWS Account with S3 access
- AWS CLI configured with credentials

## Setup

1. **Create a versioned S3 bucket:**

```bash
aws s3api create-bucket --bucket my-versioned-bucket-demo --region us-east-1
aws s3api put-bucket-versioning --bucket my-versioned-bucket-demo --versioning-configuration Status=Enabled
```

2. **Update configuration** in `appsettings.json`:

```json
{
  "AWS": {
    "Region": "us-east-1",
    "BucketName": "your-bucket-name"
  }
}
```

3. **Run the application:**

```bash
dotnet run --project S3VersioningDemo.Api
```

4. **Open Scalar UI** at `https://localhost:5001/scalar/v1`

## API Endpoints

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/files/{key}` | Upload a file (creates new version) |
| GET | `/files/{key}` | Download latest version |
| GET | `/files/{key}/versions` | List all versions |
| GET | `/files/{key}/versions/{versionId}` | Download specific version |
| DELETE | `/files/{key}` | Soft delete (add delete marker) |
| POST | `/files/{key}/restore/{versionId}` | Restore a previous version |
| POST | `/files/{key}/recover` | Recover deleted file |
| DELETE | `/files/{key}/versions/{versionId}` | Permanently delete version |
| DELETE | `/files/{key}/all-versions` | Permanently delete all versions |

## License

MIT
