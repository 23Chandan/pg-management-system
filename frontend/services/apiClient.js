const axios = require('axios');

const API_BASE_URL = (process.env.API_BASE_URL || 'http://localhost:5086').replace(/\/+$/, '');

function createApiClient(token = null, ownerId = null) {
    const headers = {
        'Content-Type': 'application/json'
    };

    if (token) {
        headers['Authorization'] = `Bearer ${token}`;
    }

    if (ownerId) {
        headers['X-Owner-Id'] = String(ownerId);
    }

    return axios.create({
        baseURL: API_BASE_URL,
        headers,
        timeout: 15000
    });
}

function extractApiError(error, fallback = 'An unexpected error occurred.') {
    if (!error) return fallback;

    if (error.response && error.response.data) {
        const data = error.response.data;
        if (typeof data === 'string' && data.trim().length > 0) {
            return data;
        }
        if (data.message) {
            return data.message;
        }
        if (data.title) {
            return data.title;
        }
        if (data.errors && typeof data.errors === 'object') {
            const firstKey = Object.keys(data.errors)[0];
            if (firstKey && Array.isArray(data.errors[firstKey]) && data.errors[firstKey][0]) {
                return data.errors[firstKey][0];
            }
        }
    }

    if (error.code === 'ECONNREFUSED') {
        return `Cannot reach backend API at ${API_BASE_URL}. Please ensure PgManagement.Api is running.`;
    }

    return error.message || fallback;
}

module.exports = {
    API_BASE_URL,
    createApiClient,
    extractApiError
};
