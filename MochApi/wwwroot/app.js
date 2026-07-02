document.addEventListener('DOMContentLoaded', () => {
    const jsonInput = document.getElementById('jsonInput');
    const jsonError = document.getElementById('jsonError');
    const generateBtn = document.getElementById('generateBtn');
    const generateBtnText = generateBtn.querySelector('span');
    const generateLoader = document.getElementById('generateLoader');
    
    const resultSection = document.getElementById('resultSection');
    const mockIdValue = document.getElementById('mockIdValue');
    const mockUrlInput = document.getElementById('mockUrlInput');
    const copyBtn = document.getElementById('copyBtn');
    const proTipExampleUrl = document.getElementById('proTipExampleUrl');
    
    const statusCodeInput = document.getElementById('statusCodeInput');
    const delayInput = document.getElementById('delayInput');
    const testEndpointBtn = document.getElementById('testEndpointBtn');
    
    const testResultSection = document.getElementById('testResultSection');
    const actualStatusCode = document.getElementById('actualStatusCode');
    const testResponseBox = document.getElementById('testResponseBox');

    let currentMockId = null;

    // Helper: Validate JSON
    function isValidJSON(str) {
        try {
            JSON.parse(str);
            return true;
        } catch (e) {
            return false;
        }
    }

    // Input Validation
    jsonInput.addEventListener('input', () => {
        if (jsonInput.value.trim() !== '') {
            if (!isValidJSON(jsonInput.value)) {
                jsonInput.classList.add('invalid');
                jsonError.classList.add('visible');
            } else {
                jsonInput.classList.remove('invalid');
                jsonError.classList.remove('visible');
            }
        } else {
            jsonInput.classList.remove('invalid');
            jsonError.classList.remove('visible');
        }
    });

    // Generate Mock API
    generateBtn.addEventListener('click', async () => {
        const payloadStr = jsonInput.value.trim();
        
        if (!payloadStr) {
            jsonInput.classList.add('invalid');
            jsonError.textContent = 'Please enter a JSON payload.';
            jsonError.classList.add('visible');
            return;
        }

        if (!isValidJSON(payloadStr)) {
            jsonInput.classList.add('invalid');
            jsonError.textContent = 'Invalid JSON format.';
            jsonError.classList.add('visible');
            return; 
        }

        const payload = JSON.parse(payloadStr);

        // UI Loading State
        generateBtn.disabled = true;
        generateBtnText.style.display = 'none';
        generateLoader.style.display = 'block';
        
        // Hide previous results
        resultSection.classList.add('hidden');
        testResultSection.classList.add('hidden');

        try {
            const response = await fetch('/api/Mock', {
                method: 'PUT',
                headers: {
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify(payload)
            });

            if (!response.ok) {
                throw new Error(`Failed to generate: ${response.status} ${response.statusText}`);
            }

            let data;
            const textResponse = await response.text();
            
            try {
                data = JSON.parse(textResponse);
            } catch (e) {
                // Not JSON, assume it's just the ID
                data = { id: textResponse.replace(/['"]/g, '') };
            }

            // Fallback parsing based on common patterns
            currentMockId = data.id || data.mockId || data;
            const fullUrl = data.url || `${window.location.origin}/api/Mock/${currentMockId}`;

            mockIdValue.textContent = currentMockId;
            mockUrlInput.value = fullUrl;
            proTipExampleUrl.textContent = `${fullUrl}?status=500&delay=2000`;

            // Show result section
            resultSection.classList.remove('hidden');

        } catch (error) {
            console.error(error);
            alert(error.message || 'An error occurred while generating the mock API.');
        } finally {
            generateBtn.disabled = false;
            generateBtnText.style.display = 'block';
            generateLoader.style.display = 'none';
        }
    });

    // Copy URL
    copyBtn.addEventListener('click', () => {
        mockUrlInput.select();
        document.execCommand('copy');
        
        // Brief visual feedback
        const originalTitle = copyBtn.title;
        copyBtn.title = 'Copied!';
        const originalHtml = copyBtn.innerHTML;
        
        copyBtn.innerHTML = `<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" style="color: var(--success);"><polyline points="20 6 9 17 4 12"></polyline></svg>`;
        
        setTimeout(() => {
            copyBtn.title = originalTitle;
            copyBtn.innerHTML = originalHtml;
        }, 2000);
    });

    // Test Endpoint
    testEndpointBtn.addEventListener('click', async () => {
        if (!currentMockId) return;

        const status = statusCodeInput.value || 200;
        const delay = delayInput.value || 0;

        testEndpointBtn.disabled = true;
        testEndpointBtn.textContent = 'Testing...';
        testResultSection.classList.add('hidden');

        const testUrl = `/api/Mock/${currentMockId}?status=${status}&delay=${delay}`;

        try {
            const startTime = Date.now();
            const response = await fetch(testUrl);
            const endTime = Date.now();
            
            let responseData;
            const contentType = response.headers.get('content-type');
            if (contentType && contentType.includes('application/json')) {
                responseData = await response.json();
                responseData = JSON.stringify(responseData, null, 2);
            } else {
                responseData = await response.text();
            }

            // Update UI
            actualStatusCode.textContent = `${response.status} ${response.statusText} (${endTime - startTime}ms)`;
            actualStatusCode.className = 'status-badge ' + (response.ok ? 'success' : 'error');
            
            testResponseBox.textContent = responseData || '(Empty Response)';
            testResultSection.classList.remove('hidden');

            // Scroll to result
            testResultSection.scrollIntoView({ behavior: 'smooth', block: 'nearest' });

        } catch (error) {
            actualStatusCode.textContent = 'Network Error';
            actualStatusCode.className = 'status-badge error';
            testResponseBox.textContent = error.message;
            testResultSection.classList.remove('hidden');
        } finally {
            testEndpointBtn.disabled = false;
            testEndpointBtn.textContent = 'Test Endpoint';
        }
    });

    // Modal Logic
    const infoModal = document.getElementById('infoModal');
    const closeModalBtn = document.getElementById('closeModalBtn');
    const aboutSiteLink = document.getElementById('aboutSiteLink');
    
    if (aboutSiteLink && infoModal) {
        aboutSiteLink.addEventListener('click', (e) => {
            e.preventDefault();
            infoModal.classList.add('modal-window--show');
        });
    }

    if (closeModalBtn && infoModal) {
        closeModalBtn.addEventListener('click', () => {
            infoModal.classList.remove('modal-window--show');
        });
    }
});
