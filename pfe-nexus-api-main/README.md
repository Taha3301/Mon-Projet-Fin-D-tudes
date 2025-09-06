# 🚀 PFE Nexus API

A robust ASP.NET Core backend for the PFE Nexus e-commerce platform.

![GitHub stars](https://img.shields.io/github/stars/CodeBySouhaib/pfe-nexus-api?style=social)
![GitHub forks](https://img.shields.io/github/forks/CodeBySouhaib/pfe-nexus-api?style=social)
![GitHub issues](https://img.shields.io/github/issues/CodeBySouhaib/pfe-nexus-api)
![GitHub pull requests](https://img.shields.io/github/issues-pr/CodeBySouhaib/pfe-nexus-api)

## 📋 Table of Contents
- [Overview](#-overview)
- [Features](#-features)
- [Tech Stack](#-tech-stack)
- [Project Structure](#-project-structure)
- [Getting Started](#-getting-started)
- [API Documentation](#-api-documentation)
- [Database](#-database)
- [Real-time Communication](#-real-time-communication)
- [Authentication & Authorization](#-authentication--authorization)
- [Deployment](#-deployment)
- [Contributing](#-contributing)
- [License](#-license)

## 🌟 Overview
PFE Nexus API is a high-performance backend built with ASP.NET Core, providing a robust foundation for the PFE Nexus e-commerce platform. It offers a comprehensive set of RESTful endpoints, real-time communication capabilities, and secure authentication mechanisms.

## ✨ Features
- **RESTful API**
  - Comprehensive endpoints for all e-commerce operations
  - Standardized response formats
  - Proper HTTP status codes
- **Real-time Communication**
  - SignalR integration for instant updates
  - Notification system
  - Live chat support
- **Database Management**
  - Entity Framework Core ORM
  - Code-first migrations
  - Optimized queries
- **Security**
  - JWT-based authentication
  - Role-based authorization
  - Input validation and sanitization
  - HTTPS enforcement
- **Advanced Features**
  - Caching mechanisms
  - Request rate limiting
  - Background services
  - File upload handling

## 🛠 Tech Stack
- **Framework**: ASP.NET Core 8
- **Language**: C# 12
- **Database**: SQL Server/PostgreSQL
- **ORM**: Entity Framework Core
- **Authentication**: JWT Bearer
- **Real-time**: SignalR
- **Documentation**: Swagger/OpenAPI
- **Testing**: xUnit, Moq
- **CI/CD**: GitHub Actions
- **Containerization**: Docker

## 📂 Project Structure
```
PfeNexusApi/
│── Controllers/      # API controllers
│── Models/           # Data models
│── DTO/              # Data Transfer Objects
│── Services/         # Business logic and services
│── Data/             # Database context and repositories
│── Migrations/       # EF Core migrations
│── Middleware/       # Custom middleware components
│── Hubs/             # SignalR hubs for real-time communication
│── Program.cs        # Application entry point and configuration
│── appsettings.json  # Configuration settings
```

## 🚀 Getting Started

### Prerequisites
- .NET 8 SDK
- SQL Server/PostgreSQL
- Visual Studio 2022, VS Code, or Rider

### Installation

1. **Clone the Repository**
   ```bash
   git clone https://github.com/CodeBySouhaib/pfe-nexus-api.git
   cd pfe-nexus-api
   ```

2. **Restore Dependencies**
   ```bash
   dotnet restore
   ```

3. **Configure Database**
   Update the connection string in `appsettings.json`:
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "Server=localhost;Database=PfeNexus;User Id=sa;Password=YourPassword;"
   }
   ```

4. **Apply Migrations**
   ```bash
   dotnet ef database update
   ```

5. **Run the Application**
   ```bash
   dotnet run
   ```
   The API will be available at `https://localhost:5055` (HTTPS) and `http://localhost:5056` (HTTP).

## 📡 API Documentation
The API is thoroughly documented with Swagger/OpenAPI. When running the application, you can access the documentation at:
```
https://localhost:5055/swagger
```

This provides an interactive UI where you can:
- View all available endpoints
- Understand request and response models
- Test API calls directly
- Authenticate with JWT tokens

## 💾 Database
PFE Nexus API uses Entity Framework Core with a code-first approach for database management.

### Entity Models
Key entities in the system include:
- User
- Product
- Category
- Order
- OrderItem
- Cart
- Review
- Payment

### Running Migrations
To create a new migration after model changes:
```bash
dotnet ef migrations add MigrationName
```

To apply migrations to the database:
```bash
dotnet ef database update
```

## 🔄 Real-time Communication
The application leverages SignalR for real-time features:

### SignalR Hubs
- **NotificationHub**: For user notifications
- **ChatHub**: For customer support chat
- **ProductHub**: For real-time product updates

### Client Connection
From the frontend, connect to SignalR hubs:
```javascript
const connection = new signalR.HubConnectionBuilder()
  .withUrl("/api/hubs/notification")
  .build();

connection.start().then(() => {
  console.log("Connected to NotificationHub");
});
```

## 🔐 Authentication & Authorization
The API uses JWT (JSON Web Tokens) for authentication:

### Authentication Flow
1. User submits credentials to `/api/auth/login`
2. Server validates credentials and returns a JWT token
3. Client includes the token in the Authorization header for subsequent requests

### Role-based Authorization
API endpoints are secured with role-based policies:
- **Admin**: Full system access
- **Manager**: Product and order management
- **Customer**: Personal order management and shopping

## 🌐 Deployment

### Docker Deployment
1. **Build the Docker Image**
   ```bash
   docker build -t pfe-nexus-api .
   ```

2. **Run the Container**
   ```bash
   docker run -p 5055:80 -e "ConnectionStrings__DefaultConnection=Server=db;Database=PfeNexus;User=sa;Password=YourPassword;" pfe-nexus-api
   ```

### Cloud Deployment
The application can be deployed to:
- **Azure App Service**
- **AWS Elastic Beanstalk**
- **Heroku**

## 🤝 Contributing
We welcome contributions! Please follow these steps:

1. Fork the repository
2. Create a feature branch (`git checkout -b feature/amazing-feature`)
3. Commit your changes (`git commit -m 'Add amazing feature'`)
4. Push to the branch (`git push origin feature/amazing-feature`)
5. Open a Pull Request

Please ensure your code follows the project's coding standards and includes appropriate tests.

## 📄 License
This project is licensed under the MIT License - see the LICENSE file for details.

---

Built with ❤️ by [CodeBySouhaib](https://github.com/CodeBySouhaib)

