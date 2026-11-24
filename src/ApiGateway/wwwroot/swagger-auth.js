(function () {
    const originalFetch = window.fetch;
 
    window.fetch = async function (...args) {
        const response = await originalFetch.apply(this, args);
 
        try {
            const requestUrl =
                typeof args[0] === "string"
                    ? args[0]
                    : args[0].url;
 
            // Detect a successful login request
            if (
                requestUrl &&
                requestUrl.toLowerCase().includes("/api/auth/login") &&
                response.ok
            ) {
                const result = await response.clone().json();
 
                // Your API returns the token inside data.token
                const token = result?.data?.token;
 
                if (result?.success && token) {
                    const authorization = {
                        Bearer: {
                            name: "Bearer",
                            schema: {
                                type: "http",
                                scheme: "bearer",
                                bearerFormat: "JWT"
                            },
                            value: token
                        }
                    };
 
                    // Wait until Swagger UI is initialized
                    const authorizeSwagger = () => {
                        if (window.ui?.authActions?.authorize) {
                            window.ui.authActions.authorize(authorization);
                            console.log(
                                "JWT token automatically added to Swagger."
                            );
                        } else {
                            setTimeout(authorizeSwagger, 200);
                        }
                    };
 
                    authorizeSwagger();
                }
            }
        } catch (error) {
            console.error("Automatic Swagger authorization failed:", error);
        }
 
        return response;
    };
})();