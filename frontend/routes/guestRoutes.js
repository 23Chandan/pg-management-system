const crypto = require('crypto');
const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { handleApiUnauthorized, requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash, setPaidReceipt } = require('../middleware/flash');
const { resolveFrontendBaseUrl } = require('../services/appUrl');

const router = express.Router();

router.use(requireAuth, requireRole('Guest'));

router.get('/', async (req, res) => {
    const api = createApiClient(req.authToken);
    const activeTab = String(req.query.tab || 'stay').trim();

    try {
        const [staysRes, invoicesRes, onboardingPaymentsRes, complaintsRes, menusRes, noticesRes] = await Promise.all([
            api.get('/api/guests/my-stay'),
            api.get('/api/invoices'),
            api.get('/api/onboarding-payments/my'),
            api.get('/api/complaints').catch(() => ({ data: [] })),
            api.get('/api/food-menus').catch(() => ({ data: [] })),
            api.get('/api/notices').catch(() => ({ data: [] }))
        ]);

        const stays = staysRes.data || [];
        const invoices = invoicesRes.data || [];
        const onboardingPayments = onboardingPaymentsRes.data || [];
        const complaints = complaintsRes.data || [];
        const foodMenus = menusRes.data || [];
        const notices = noticesRes.data || [];
        const activeStay = stays.find(s => s.isActive) || stays[0] || null;
        const totalDue = invoices.reduce((sum, inv) => sum + Number(inv.balanceDue || 0), 0);
        const totalPaid = invoices.reduce((sum, inv) => sum + Number(inv.amountPaid || 0), 0);
        const payments = invoices
            .flatMap(inv => (inv.payments || []).map(p => ({ ...p, billingMonth: inv.billingMonth })))
            .sort((a, b) => new Date(b.paidAt) - new Date(a.paidAt));

        return res.render('guest/dashboard', {
            title: 'Guest Portal — My Stay & Rent',
            activeTab,
            stays,
            activeStay,
            invoices,
            payments,
            onboardingPayments,
            complaints,
            foodMenus,
            notices,
            totals: {
                totalDue,
                totalPaid,
                unpaidCount: invoices.filter(i => i.status !== 'Paid').length
            }
        });
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to load Guest Portal.'));
        return res.render('guest/dashboard', {
            title: 'Guest Portal — My Stay & Rent',
            activeTab,
            stays: [],
            activeStay: null,
            invoices: [],
            payments: [],
            onboardingPayments: [],
            complaints: [],
            foodMenus: [],
            notices: [],
            totals: { totalDue: 0, totalPaid: 0, unpaidCount: 0 }
        });
    }
});

router.post('/invoices/:id/razorpay-order', async (req, res) => {
    const api = createApiClient(req.authToken);

    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/razorpay-order`);
        return res.json(data);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Unable to initiate Razorpay order.')
        });
    }
});

if (process.env.NODE_ENV !== 'production') {
    router.post('/invoices/:id/simulate-payment', async (req, res) => {
        const secret = process.env.RAZORPAY_WEBHOOK_SECRET;
        if (!secret) {
            setFlash(res, 'danger', 'RAZORPAY_WEBHOOK_SECRET is not configured in environment.');
            return res.redirect('/guest');
        }
        const orderId = req.body.orderId;
        const amountInPaise = Number(req.body.amountInPaise);
        const method = req.body.method || 'upi';

        if (!orderId || !Number.isFinite(amountInPaise) || amountInPaise <= 0) {
            setFlash(res, 'danger', 'Invalid simulated payment parameters.');
            return res.redirect('/guest');
        }

        const payload = JSON.stringify({
            event: 'payment.captured',
            payload: {
                payment: {
                    entity: {
                        id: `pay_sim_${crypto.randomBytes(8).toString('hex')}`,
                        order_id: orderId,
                        amount: Math.round(amountInPaise),
                        method,
                        notes: {
                            invoiceId: String(req.params.id)
                        }
                    }
                }
            }
        });

        const signature = crypto
            .createHmac('sha256', secret)
            .update(payload)
            .digest('hex');

        try {
            const api = createApiClient();
            await api.post('/api/webhooks/razorpay', payload, {
                headers: {
                    'Content-Type': 'application/json',
                    'X-Razorpay-Signature': signature
                },
                transformRequest: [(data) => data]
            });
            setFlash(res, 'success', 'Online payment captured and receipt generated!');
        } catch (err) {
            setFlash(res, 'danger', extractApiError(err, 'Simulated Razorpay capture failed.'));
        }

        return res.redirect('/guest');
    });
}

router.post('/invoices/:id/cashfree-order', async (req, res) => {
    const api = createApiClient(req.authToken);
    const returnUrl = `${resolveFrontendBaseUrl(req)}/guest/payments/cashfree/return?order_id={order_id}`;

    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/cashfree-order`, { returnUrl });
        return res.json(data);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Unable to initiate Cashfree order.')
        });
    }
});

router.get('/payments/cashfree/return', async (req, res) => {
    const orderId = String(req.query.order_id || req.query.orderId || '').trim();
    if (!orderId) {
        setFlash(res, 'danger', 'Cashfree return callback is missing order_id.');
        return res.redirect('/guest');
    }

    const api = createApiClient(req.authToken);
    try {
        const { data } = await api.post('/api/invoices/cashfree/verify', { orderId });
        if (data.status === 'paid' || data.status === 'already_processed') {
            setFlash(
                res,
                'success',
                `Cashfree payment verified (${data.paymentId || orderId})! Invoice status: ${data.invoiceStatus}.`
            );
        } else {
            setFlash(
                res,
                'warning',
                `Cashfree order ${data.orderId} status is ${data.orderStatus || 'PENDING'}.`
            );
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Unable to verify Cashfree payment status.'));
    }

    return res.redirect('/guest');
});

if (process.env.NODE_ENV !== 'production') {
    router.post('/invoices/:id/simulate-cashfree-payment', async (req, res) => {
        const secret = process.env.CASHFREE_WEBHOOK_SECRET;
        if (!secret) {
            setFlash(res, 'danger', 'CASHFREE_WEBHOOK_SECRET is not configured in environment.');
            return res.redirect('/guest');
        }
        const orderId = String(req.body.orderId || '').trim();
        const amount = Number(req.body.amount);
        const paymentGroup = String(req.body.paymentGroup || 'upi').trim();

        if (!orderId || !Number.isFinite(amount) || amount <= 0) {
            setFlash(res, 'danger', 'Invalid simulated Cashfree payment parameters.');
            return res.redirect('/guest');
        }

        const timestamp = String(Date.now());
        const payload = JSON.stringify({
            type: 'PAYMENT_SUCCESS_WEBHOOK',
            data: {
                order: {
                    order_id: orderId,
                    order_amount: Number(amount.toFixed(2)),
                    order_currency: 'INR',
                    order_tags: {
                        invoiceId: String(req.params.id)
                    }
                },
                payment: {
                    cf_payment_id: `cf_pay_sim_${crypto.randomBytes(6).toString('hex')}`,
                    payment_status: 'SUCCESS',
                    payment_amount: Number(amount.toFixed(2)),
                    payment_group: paymentGroup
                }
            }
        });

        const signature = crypto
            .createHmac('sha256', secret)
            .update(`${timestamp}${payload}`)
            .digest('base64');

        try {
            const api = createApiClient();
            await api.post('/api/webhooks/cashfree', payload, {
                headers: {
                    'Content-Type': 'application/json',
                    'x-webhook-timestamp': timestamp,
                    'x-webhook-signature': signature
                },
                transformRequest: [(data) => data]
            });
            setFlash(res, 'success', 'Cashfree payment captured and receipt generated!');
        } catch (err) {
            setFlash(res, 'danger', extractApiError(err, 'Simulated Cashfree capture failed.'));
        }

        return res.redirect('/guest');
    });
}

router.post('/onboarding-payments/:id/verify', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const { data } = await api.post(`/api/onboarding-payments/${req.params.id}/verify`);
        if (data.resultStatus === 'paid' || data.resultStatus === 'already_paid') {
            setPaidReceipt(res, data.payment);
            setFlash(
                res,
                'success',
                `Payment Successful! (${data.payment.transactionId || data.payment.cashfreeLinkId}).`
            );
        } else {
            setFlash(
                res,
                'warning',
                `Cashfree payment status is ${data.cashfreeLinkStatus || 'ACTIVE'} (still Pending).`
            );
        }
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Unable to verify Cashfree payment status.'));
    }

    return res.redirect('/guest');
});

router.post('/onboarding-payments/sync-pending', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const { data } = await api.post('/api/onboarding-payments/sync-pending');
        if (data.newlyPaidCount > 0 && data.newlyPaidPayments?.length > 0) {
            const first = data.newlyPaidPayments[0];
            setPaidReceipt(res, first);
            setFlash(
                res,
                'success',
                `Payment Successful! Your payment of INR ${Number(first.amount).toFixed(2)} is confirmed.`
            );
        }
    return res.json(data);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        return res.status(err.response?.status || 400).json({ message: extractApiError(err) });
    }
});

router.post('/invoices/:id/upi-proof', async (req, res) => {
    const api = createApiClient(req.authToken);
    const proofScreenshotUrl = String(req.body.proofScreenshotUrl || '').trim();
    const base64Data = String(req.body.proofImageBase64 || '').trim();
    let proofFileKey = null;

    try {
        if (base64Data) {
            const match = /^data:image\/(png|jpeg|jpg|webp|gif);base64,([A-Za-z0-9+/=]+)$/i.exec(base64Data);
            if (!match) {
                setFlash(res, 'danger', 'Uploaded proof must be a valid PNG, JPG, WEBP, or GIF image.');
                return res.redirect('/guest');
            }
            const buffer = Buffer.from(match[2], 'base64');
            if (buffer.length > 5 * 1024 * 1024) {
                setFlash(res, 'danger', 'Receipt screenshot must be smaller than 5 MB.');
                return res.redirect('/guest');
            }
            const uploadRes = await api.post('/api/files/upi-proof', {
                invoiceId: Number(req.params.id),
                dataUrl: base64Data
            });
            proofFileKey = uploadRes.data?.fileKey || null;
        }

        if (!proofFileKey && !proofScreenshotUrl) {
            setFlash(res, 'danger', 'Please upload a UPI receipt screenshot or provide a screenshot URL.');
            return res.redirect('/guest');
        }

        await api.post(`/api/invoices/${req.params.id}/upi-proof`, {
            amount: Number(req.body.amount),
            utrReference: req.body.utrReference,
            proofScreenshotUrl: proofFileKey ? null : proofScreenshotUrl,
            proofFileKey
        });
        setFlash(res, 'success', 'UPI payment proof submitted! Awaiting Owner/Manager approval.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to submit UPI payment proof.'));
    }

    return res.redirect('/guest');
});

router.post('/stays/:stayId/give-notice', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.post(`/api/guests/stays/${req.params.stayId}/give-notice`, {
            expectedCheckoutDate: req.body.expectedCheckoutDate,
            noticeGivenDate: req.body.noticeGivenDate || null
        });
        setFlash(res, 'success', `Checkout notice recorded for ${req.body.expectedCheckoutDate}.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to submit checkout notice.'));
    }
    return res.redirect('/guest');
});

router.post('/complaints', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.post('/api/complaints', {
            guestStayId: req.body.guestStayId ? Number(req.body.guestStayId) : null,
            title: req.body.title,
            description: req.body.description,
            category: req.body.category
        });
        setFlash(res, 'success', 'Maintenance complaint submitted! PG staff will review it shortly.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to submit complaint.'));
    }
    return res.redirect('/guest?tab=support');
});

router.post('/profile', async (req, res) => {
    const api = createApiClient(req.authToken);
    const idProofUrl = String(req.body.idProofUrl || '').trim();
    const base64Data = String(req.body.idProofImageBase64 || '').trim();
    let idProofFileKey = null;

    try {
        if (base64Data) {
            const match = /^data:image\/(png|jpeg|jpg|webp|gif);base64,([A-Za-z0-9+/=]+)$/i.exec(base64Data);
            if (!match) {
                setFlash(res, 'danger', 'Uploaded ID proof must be a valid PNG, JPG, WEBP, or GIF image.');
                return res.redirect('/guest?tab=profile');
            }
            const buffer = Buffer.from(match[2], 'base64');
            if (buffer.length > 5 * 1024 * 1024) {
                setFlash(res, 'danger', 'ID proof image must be smaller than 5 MB.');
                return res.redirect('/guest?tab=profile');
            }
            const uploadRes = await api.post('/api/files/my-id-proof', {
                dataUrl: base64Data
            });
            idProofFileKey = uploadRes.data?.fileKey || null;
        }

        await api.put('/api/guests/my-profile', {
            phone: req.body.phone,
            email: req.body.email,
            emergencyContactName: req.body.emergencyContactName || null,
            emergencyContactPhone: req.body.emergencyContactPhone || null,
            idProofType: req.body.idProofType || null,
            idProofNumber: req.body.idProofNumber || null,
            idProofUrl: idProofFileKey ? null : (idProofUrl || null),
            idProofFileKey
        });
        setFlash(res, 'success', 'Profile & KYC details updated successfully.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update profile & KYC details.'));
    }

    return res.redirect('/guest?tab=profile');
});

router.get('/stays/:stayId/id-proof', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const { data } = await api.get(`/api/files/id-proof/sign/${req.params.stayId}`);
        if (!data?.signedUrl) {
            return res.status(404).send('No private ID document on file.');
        }
        const fileRes = await api.get(data.signedUrl, { responseType: 'arraybuffer' });
        const contentType = fileRes.headers['content-type'] || 'application/octet-stream';
        res.setHeader('Content-Type', contentType);
        res.setHeader('Cache-Control', 'no-store');
        return res.send(Buffer.from(fileRes.data));
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        const status = err.response?.status || 500;
        return res.status(status).send(extractApiError(err, 'Unable to load private ID proof document.'));
    }
});

router.get('/payments/:paymentId/proof', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const { data } = await api.get(`/api/files/upi-proof/sign/${req.params.paymentId}`);
        if (!data?.signedUrl) {
            return res.status(404).send('No private payment proof on file.');
        }
        const fileRes = await api.get(data.signedUrl, { responseType: 'arraybuffer' });
        const contentType = fileRes.headers['content-type'] || 'application/octet-stream';
        res.setHeader('Content-Type', contentType);
        res.setHeader('Cache-Control', 'no-store');
        return res.send(Buffer.from(fileRes.data));
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        const status = err.response?.status || 500;
        return res.status(status).send(extractApiError(err, 'Unable to load private payment proof.'));
    }
});

module.exports = router;
