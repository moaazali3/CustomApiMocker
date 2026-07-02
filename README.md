# Custom API Mocker

A lightweight, fully-functional Custom API Mocker built with a **.NET Core** backend and a sleek, modern **Vanilla HTML/CSS/JS** frontend. It allows developers to instantly spin up mock API endpoints with custom JSON responses to simulate real-world backend behavior for frontend development.

## 🚀 Features

*   **Instant Mock Generation:** Paste any valid JSON payload and get an instant, unique Mock ID and URL.
*   **Dynamic Response Simulation:** Test how your application handles different server states by appending query parameters directly to your generated URL:
    *   `status`: Simulate any HTTP status code (e.g., `200`, `404`, `500`).
    *   `delay`: Simulate network latency or slow server responses in milliseconds (e.g., `2000` for a 2-second delay).
*   **Built-in Test Client:** An on-page testing tool to quickly fire requests to your generated endpoint and inspect the raw response and actual status code.
*   **Modern UI:** A beautiful, responsive "Glassmorphism" dark-mode interface that is clean and user-friendly.

## 🛠️ Technology Stack

*   **Backend:** .NET Core Web API
    *   Utilizes `IMemoryCache` to store mock payloads in-memory.
    *   Payloads are automatically set to expire after 24 hours.
*   **Frontend:** Vanilla HTML, CSS, and JavaScript (No external frameworks or libraries needed).
    *   Served directly from the `wwwroot` directory via .NET static file serving.

## 📦 Getting Started

### Prerequisites
*   [.NET SDK](https://dotnet.microsoft.com/download) (Version 6.0 or higher recommended)

### Running Locally

1.  Clone this repository.
2.  Navigate to the project directory:
    ```bash
    cd MochApi/MochApi
    ```
3.  Ensure your `Program.cs` is configured to serve static files. You should have these lines before `app.Run()`:
    ```csharp
    app.UseDefaultFiles();
    app.UseStaticFiles();
    ```
4.  Run the application:
    ```bash
    dotnet run
    ```
5.  Open your browser and navigate to the local server URL (e.g., `http://localhost:5000` or `https://localhost:5001` based on your launch settings). You will see the Custom API Mocker interface.

## 💡 How to Use

1.  **Enter JSON:** Type or paste your desired JSON payload into the "JSON Payload" textarea.
2.  **Generate:** Click the **Generate Mock API** button. The system will create a unique endpoint for you.
3.  **Copy URL:** Use the copy button next to the generated URL to use it in your frontend application.
4.  **Test Endpoint:** 
    *   Use the **Test Control** section below the URL to simulate different scenarios. 
    *   Enter a **Status Code** (e.g., `500`) and a **Delay** (e.g., `1500`).
    *   Click **Test Endpoint** to see the result right on the page.
    *   *Pro Tip:* You can also test this manually in your browser or Postman using query parameters: `https://localhost:5001/api/Mock/{mock-id}?status=500&delay=1500`

## 📂 Project Structure

*   `Controllers/MockController.cs`: The core API logic handling `PUT` requests to create mocks and `GET` requests to retrieve them.
*   `wwwroot/`: Contains the frontend assets.
    *   `index.html`: The main user interface.
    *   `style.css`: Glassmorphism styling and dark mode theme.
    *   `app.js`: Frontend logic, JSON validation, and API interaction.
