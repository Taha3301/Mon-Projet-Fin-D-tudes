using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PfeNexusApi.Models;
using PfeNexusApi.DTO;

namespace PfeNexusApi.Services
{
    public class EmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        // Existing method to send verification email
        public async Task<bool> SendVerificationEmail(string toEmail, string verificationCode)
        {
            try
            {
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var port = int.Parse(_configuration["EmailSettings:Port"]);
                var username = _configuration["EmailSettings:Username"];
                var password = _configuration["EmailSettings:Password"];
                var senderEmail = _configuration["EmailSettings:SenderEmail"];

                var client = new SmtpClient(smtpServer)
                {
                    Port = port,
                    Credentials = new NetworkCredential(username, password),
                    EnableSsl = true
                };

                var body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #5b21b6; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                        .code-container {{ background-color: #2d3748; color: white; padding: 15px; border-radius: 5px; font-size: 24px; text-align: center; letter-spacing: 5px; margin: 20px 0; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>Verification Code</h2>
                        </div>
                        <div class='content'>
                            <p>Please use the verification code below to complete your request:</p>
                            <div class='code-container'>
                                <strong>{verificationCode}</strong>
                            </div>
                            <p>This code will expire in 10 minutes for security reasons.</p>
                        </div>
                        <div class='footer'>
                            <p>If you didn't request this code, please ignore this email.</p>
                        </div>
                    </div>
                </body>
                </html>";

                var mailMessage = new MailMessage
                {
                    From = new MailAddress(senderEmail),
                    Subject = "Your Verification Code",
                    Body = body,
                    IsBodyHtml = true
                };

                mailMessage.To.Add(toEmail);
                await client.SendMailAsync(mailMessage);

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send email to {toEmail}: {ex.Message}");
                return false;
            }
        }

        // Method to send general emails
        public async Task<bool> SendEmailAsync(string toEmail, string subject, string body, string attachmentPath = null)
        {
            try
            {
                _logger.LogInformation($"Preparing to send email to {toEmail} with subject '{subject}'");
                
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var port = int.Parse(_configuration["EmailSettings:Port"]);
                var username = _configuration["EmailSettings:Username"];
                var password = _configuration["EmailSettings:Password"];
                var senderEmail = _configuration["EmailSettings:SenderEmail"];
                
                _logger.LogInformation($"Email settings: Server={smtpServer}, Port={port}, Username={username}, SenderEmail={senderEmail}");

                if (string.IsNullOrEmpty(smtpServer) || string.IsNullOrEmpty(username) || 
                    string.IsNullOrEmpty(password) || string.IsNullOrEmpty(senderEmail))
                {
                    _logger.LogError("Email settings are missing or incomplete");
                    return false;
                }

                var client = new SmtpClient(smtpServer)
                {
                    Port = port,
                    Credentials = new NetworkCredential(username, password),
                    EnableSsl = true
                };

                var mailMessage = new MailMessage
                {
                    From = new MailAddress(senderEmail),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = true
                };

                // Add attachment if a path is provided
                if (!string.IsNullOrEmpty(attachmentPath))
                {
                    _logger.LogInformation($"Attempting to attach file: {attachmentPath}");

                    // Check if the path is a relative path within wwwroot
                    if (attachmentPath.StartsWith("invoices/"))
                    {
                        string fullPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", attachmentPath);
                        _logger.LogInformation($"Converting relative path to full path: {fullPath}");

                        if (System.IO.File.Exists(fullPath))
                        {
                            var attachment = new Attachment(fullPath, MediaTypeNames.Application.Pdf);
                            mailMessage.Attachments.Add(attachment);
                            _logger.LogInformation($"Successfully attached file: {fullPath}");
                        }
                        else
                        {
                            _logger.LogWarning($"File not found at path: {fullPath}");
                        }
                    }
                    else if (System.IO.File.Exists(attachmentPath))
                    {
                        var attachment = new Attachment(attachmentPath, MediaTypeNames.Application.Pdf);
                        mailMessage.Attachments.Add(attachment);
                        _logger.LogInformation($"Successfully attached file: {attachmentPath}");
                    }
                    else
                    {
                        _logger.LogWarning($"File not found at path: {attachmentPath}");
                    }
                }

                mailMessage.To.Add(toEmail);
                _logger.LogInformation($"Attempting to send email to {toEmail}");
                
                await client.SendMailAsync(mailMessage);
                _logger.LogInformation($"Email sent successfully to {toEmail} with subject '{subject}'");

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send email to {toEmail}: {ex.Message}");
                if (ex.InnerException != null)
                {
                    _logger.LogError($"Inner exception: {ex.InnerException.Message}");
                }
                _logger.LogError($"Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        // Send order confirmation email with invoice link
        public async Task<bool> SendOrderConfirmationEmailAsync(Order order, string customerEmail, string customerName, string invoicePdfPath = null)
        {
            var subject = $"Order Confirmation - Order #{order.OrderId}";

            // Get base URL from configuration
            var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";

            // Create download link for the order
            string orderLink = $"{baseUrl}/orders?highlight={order.OrderId}";

            var body = $@"
            <html>
            <head>
                <style>
                    body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                    .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                    .header {{ background-color: #4f46e5; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                    .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                    .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    .order-details {{ margin: 20px 0; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #4f46e5; }}
                    .thank-you {{ font-weight: bold; margin-top: 20px; color: #4f46e5; }}
                    .button {{ display: inline-block; background-color: #5b21b6; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                    .button:hover {{ background-color: #7c3aed; }}
                </style>
            </head>
            <body>
                <div class='container'>
                    <div class='header'>
                        <h2>Order Confirmation</h2>
                    </div>
                    <div class='content'>
                        <p>Hello {customerName},</p>
                        <p>Thank you for your order. We're pleased to confirm that we've received your order.</p>

                        <div class='order-details'>
                            <p><strong>Order Number:</strong> {order.OrderId}</p>
                            <p><strong>Order Date:</strong> {order.CreatedAt.ToString("yyyy-MM-dd HH:mm")}</p>
                            <p><strong>Total Amount:</strong> ${order.TotalAmount.ToString("F2")}</p>
                            <p><strong>Payment Method:</strong> {order.PaymentMethod}</p>
                            <p><strong>Payment Status:</strong> {(order.IsPaid ? "Paid" : "Pending")}</p>
                        </div>

                        <p>You can view your order details by clicking the button below:</p>
                        <p style='text-align: center;'>
                            <a href='{orderLink}' class='button'>View Order</a>
                        </p>

                        {(!string.IsNullOrEmpty(invoicePdfPath) ? "<p>Your invoice is attached to this email for your records.</p>" : "")}

                        <p class='thank-you'>Thank you for shopping with us!</p>
                    </div>
                    <div class='footer'>
                        <p>If you have any questions, please contact our customer service team.</p>
                    </div>
                </div>
            </body>
            </html>";

            // Make sure we have a valid PDF path to attach
            if (!string.IsNullOrEmpty(invoicePdfPath))
            {
                // Ensure the path is a full path
                string pdfPath = invoicePdfPath;
                if (invoicePdfPath.StartsWith("invoices/"))
                {
                    pdfPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", invoicePdfPath);
                }

                // Verify the file exists before trying to attach it
                if (System.IO.File.Exists(pdfPath))
                {
                    _logger.LogInformation($"Attaching invoice PDF to order confirmation email: {pdfPath}");
                    return await SendEmailAsync(customerEmail, subject, body, pdfPath);
                }
                else
                {
                    _logger.LogWarning($"Invoice PDF file not found at {pdfPath}, sending email without attachment");
                }
            }

            return await SendEmailAsync(customerEmail, subject, body);
        }

        // New method for sending order notifications to enterprise owners
        public async Task<bool> SendOrderNotificationToEnterpriseOwnerAsync(
            Order order, 
            string ownerEmail, 
            string ownerName, 
            string enterpriseName, 
            Guid subOrderId, 
            decimal subOrderAmount,
            string invoicePdfPath = null)
        {
            var subject = $"New Order Notification - Order #{order.OrderId}";

            // Get base URL from configuration
            var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";

            // Create download link for the order
            string orderLink = $"{baseUrl}/entreprise-admin-products?tab=orders&highlight={order.OrderId}";

            var body = $@"
            <html>
            <head>
                <style>
                    body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                    .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                    .header {{ background-color: #4f46e5; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                    .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                    .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    .order-details {{ margin: 20px 0; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #4f46e5; }}
                    .highlight {{ font-weight: bold; color: #4f46e5; }}
                    .button {{ display: inline-block; background-color: #5b21b6; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                    .button:hover {{ background-color: #7c3aed; }}
                </style>
            </head>
            <body>
                <div class='container'>
                    <div class='header'>
                        <h2>New Order Notification</h2>
                    </div>
                    <div class='content'>
                        <p>Hello {ownerName},</p>
                        <p>You have received a new order for <span class='highlight'>{enterpriseName}</span>.</p>

                        <div class='order-details'>
                            <p><strong>Order Number:</strong> {order.OrderId}</p>
                            <p><strong>Order Date:</strong> {order.CreatedAt.ToString("yyyy-MM-dd HH:mm")}</p>
                            <p><strong>Your Portion Amount:</strong> ${subOrderAmount.ToString("F2")}</p>
                            <p><strong>Payment Method:</strong> {order.PaymentMethod}</p>
                            <p><strong>Payment Status:</strong> {(order.IsPaid ? "Paid" : "Pending")}</p>
                        </div>

                        <p>Please log in to your enterprise dashboard to process this order:</p>
                        <p style='text-align: center;'>
                            <a href='{orderLink}' class='button'>View Order Details</a>
                        </p>

                        {(!string.IsNullOrEmpty(invoicePdfPath) ? "<p>The invoice is attached to this email for your records.</p>" : "")}

                        <p class='highlight'>Please process this order promptly to ensure timely delivery to the customer.</p>
                    </div>
                    <div class='footer'>
                        <p>This is an automated notification from the PFE Nexus platform.</p>
                    </div>
                </div>
            </body>
            </html>";

            // Make sure we have a valid PDF path to attach
            if (!string.IsNullOrEmpty(invoicePdfPath))
            {
                // Ensure the path is a full path
                string pdfPath = invoicePdfPath;
                if (invoicePdfPath.StartsWith("invoices/"))
                {
                    pdfPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", invoicePdfPath);
                }

                // Verify the file exists before trying to attach it
                if (System.IO.File.Exists(pdfPath))
                {
                    _logger.LogInformation($"Attaching invoice PDF to enterprise owner notification email: {pdfPath}");
                    return await SendEmailAsync(ownerEmail, subject, body, pdfPath);
                }
                else
                {
                    _logger.LogWarning($"Invoice PDF file not found at {pdfPath}, sending email without attachment");
                }
            }

            return await SendEmailAsync(ownerEmail, subject, body);
        }

        // Send payment confirmation email with invoice link
        public async Task<bool> SendPaymentConfirmationEmailAsync(Facture facture, string customerEmail, string customerName)
        {
            var subject = $"Payment Confirmation - Invoice #{facture.FactureCode}";

            // Get base URL from configuration
            var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";

            // Create download link to the order page
            string invoiceLink = $"{baseUrl}/factures?highlight={facture.FactureId}";

            var body = $@"
            <html>
            <head>
                <style>
                    body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                    .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                    .header {{ background-color: #4f46e5; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                    .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                    .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    .payment-details {{ margin: 20px 0; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #4f46e5; }}
                    .thank-you {{ font-weight: bold; margin-top: 20px; color: #4f46e5; }}
                    .button {{ display: inline-block; background-color: #5b21b6; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                    .button:hover {{ background-color: #7c3aed; }}
                </style>
            </head>
            <body>
                <div class='container'>
                    <div class='header'>
                        <h2>Payment Confirmation</h2>
                    </div>
                    <div class='content'>
                        <p>Hello {customerName},</p>
                        <p>Thank you for your payment. We're pleased to confirm that we've received your payment for invoice #{facture.FactureCode}.</p>

                        <div class='payment-details'>
                            <p><strong>Invoice Number:</strong> {facture.FactureCode}</p>
                            <p><strong>Payment Date:</strong> {facture.PaidAt?.ToString("yyyy-MM-dd HH:mm")}</p>
                            <p><strong>Amount:</strong> ${facture.TotalAmount.ToString("F2")}</p>
                            <p><strong>Payment Method:</strong> {facture.PaymentMethod}</p>
                        </div>

                        <p>You can view your invoice details by clicking the button below:</p>
                        <p style='text-align: center;'>
                            <a href='{invoiceLink}' class='button'>View Invoice</a>
                        </p>

                        {(!string.IsNullOrEmpty(facture.PdfPath) ? "<p>Your invoice is attached to this email for your records.</p>" : "")}

                        <p class='thank-you'>Thank you for your business!</p>
                    </div>
                    <div class='footer'>
                        <p>If you have any questions, please contact our customer service team.</p>
                    </div>
                </div>
            </body>
            </html>";

            // Check if we have a PDF to attach
            if (!string.IsNullOrEmpty(facture.PdfPath))
            {
                // Ensure the path is a full path
                string pdfPath = facture.PdfPath;
                if (facture.PdfPath.StartsWith("invoices/"))
                {
                    pdfPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", facture.PdfPath);
                }

                // Verify the file exists before trying to attach it
                if (System.IO.File.Exists(pdfPath))
                {
                    _logger.LogInformation($"Attaching invoice PDF to payment confirmation email: {pdfPath}");
                    return await SendEmailAsync(customerEmail, subject, body, pdfPath);
                }
                else
                {
                    _logger.LogWarning($"Invoice PDF file not found at {pdfPath}, sending email without attachment");
                }
            }

            return await SendEmailAsync(customerEmail, subject, body);
        }

        // Send password reset email with reset link
        public async Task<bool> SendPasswordResetEmailAsync(string toEmail, string resetToken, string userName)
        {
            try
            {
                var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";
                var resetLink = $"{baseUrl}/reset-password?token={resetToken}&email={Uri.EscapeDataString(toEmail)}";
                var subject = "Reset Your Password";

                var body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #5b21b6; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                        .button {{ display: inline-block; background-color: #5b21b6; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                        .button:hover {{ background-color: #7c3aed; }}
                        .warning {{ color: #ef4444; font-size: 12px; margin-top: 15px; background-color: #fee2e2; padding: 8px; border-radius: 5px; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>Password Reset Request</h2>
                        </div>
                        <div class='content'>
                            <p>Hello {userName},</p>
                            <p>We received a request to reset your password. If you didn't make this request, you can safely ignore this email.</p>
                            <p>To reset your password, click the button below:</p>
                            <p style='text-align: center;'>
                                <a href='{resetLink}' class='button'>Reset Password</a>
                            </p>
                            <p class='warning'>This link will expire in 1 hour for security reasons.</p>
                        </div>
                        <div class='footer'>
                            <p>If you have any questions, please contact our customer service team.</p>
                        </div>
                    </div>
                </body>
                </html>";

                return await SendEmailAsync(toEmail, subject, body);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send password reset email to {toEmail}: {ex.Message}");
                return false;
            }
        }

        // Send contact form messages to admin recipients
        public async Task<bool> SendContactMessage(ContactFormDto dto)
        {
            try
            {
                var recipients = _configuration["ContactSupport:Recipient"];
                if (string.IsNullOrEmpty(recipients))
                {
                    _logger.LogError("No recipients configured for contact support emails");
                    return false;
                }

                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var port = int.Parse(_configuration["EmailSettings:Port"]);
                var username = _configuration["EmailSettings:Username"];
                var password = _configuration["EmailSettings:Password"];
                var senderEmail = _configuration["EmailSettings:SenderEmail"];

                var client = new SmtpClient(smtpServer)
                {
                    Port = port,
                    Credentials = new NetworkCredential(username, password),
                    EnableSsl = true
                };

                // Create the email message
                var subject = $"Contact Form: {dto.Subject}";
                string additionalInfo = string.Empty;

                if (!string.IsNullOrEmpty(dto.Phone))
                {
                    additionalInfo += $"<p><strong>Phone:</strong> {dto.Phone}</p>";
                }

                if (!string.IsNullOrEmpty(dto.OrderId))
                {
                    additionalInfo += $"<p><strong>Order ID:</strong> {dto.OrderId}</p>";
                }

                var body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #5b21b6; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                        .info {{ margin-bottom: 20px; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #5b21b6; }}
                        .message {{ background-color: #f3f4f6; padding: 15px; border-left: 4px solid #5b21b6; margin-top: 20px; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>New Contact Form Submission</h2>
                        </div>
                        <div class='content'>
                            <div class='info'>
                                <p><strong>From:</strong> {dto.Name}</p>
                                <p><strong>Email:</strong> {dto.Email}</p>
                                {additionalInfo}
                            </div>
                            <div class='message'>
                                <h3>Message:</h3>
                                <p>{dto.Message.Replace("\n", "<br/>")}</p>
                            </div>
                        </div>
                    </div>
                </body>
                </html>";

                var mailMessage = new MailMessage
                {
                    From = new MailAddress(senderEmail),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = true
                };

                // Add all recipients (comma-separated in the config)
                foreach (var recipient in recipients.Split(','))
                {
                    if (!string.IsNullOrWhiteSpace(recipient))
                    {
                        mailMessage.To.Add(recipient.Trim());
                    }
                }

                // Add attachments if any
                if (dto.Attachments != null && dto.Attachments.Count > 0)
                {
                    foreach (var file in dto.Attachments)
                    {
                        if (file.Length > 0)
                        {
                            // Create a temporary file to store the attachment
                            var tempFileName = Path.GetTempFileName();
                            using (var stream = new FileStream(tempFileName, FileMode.Create))
                            {
                                await file.CopyToAsync(stream);
                            }

                            // Add the attachment to the email
                            var attachment = new Attachment(tempFileName);
                            attachment.Name = file.FileName; // Use the original file name
                            mailMessage.Attachments.Add(attachment);

                            // Clean up temp files at the end (this is handled by the garbage collector)
                        }
                    }
                }

                // Send the email
                await client.SendMailAsync(mailMessage);
                _logger.LogInformation($"Contact form email sent successfully to {recipients}");
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send contact form email: {ex.Message}");
                return false;
            }
        }

        // Send back-in-stock notification to user
        public async Task<bool> SendBackInStockNotification(string toEmail, string userName, Product product)
        {
            try
            {
                _logger.LogInformation($"Preparing back-in-stock notification for {toEmail} about product {product.Name}");
                
                var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";
                
                // Create the product URL in the format /product/name-id
                string productSlug = string.IsNullOrEmpty(product.Slug) ? 
                    product.Name.ToLower().Replace(" ", "-") : 
                    product.Slug;
                    
                var productLink = $"{baseUrl}/product/{productSlug}-{product.Id}";
                _logger.LogInformation($"Product link: {productLink}");
                
                var subject = $"{product.Name} is back in stock!";

                // Safely handle product description
                string description = product.Description ?? "No description available";
                string truncatedDescription = description.Length > 150 
                    ? description.Substring(0, 150) + "..." 
                    : description;

                var body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #5b21b6; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                        .button {{ display: inline-block; background-color: #5b21b6; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                        .button:hover {{ background-color: #7c3aed; }}
                        .product-details {{ margin: 20px 0; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #5b21b6; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>Back In Stock Alert!</h2>
                        </div>
                        <div class='content'>
                            <p>Hello {userName},</p>
                            <p>Good news! A product you were interested in is now back in stock.</p>

                            <div class='product-details'>
                                <h3>{product.Name}</h3>
                                <p>{truncatedDescription}</p>
                                <p><strong>Price:</strong> {product.Price.ToString("C", System.Globalization.CultureInfo.CreateSpecificCulture("fr-TN"))}</p>
                                <p><strong>Available Quantity:</strong> {product.StockQuantity}</p>
                            </div>

                            <p>Act fast - we can't guarantee how long it will remain in stock!</p>
                            <p style='text-align: center;'>
                                <a href='{productLink}' class='button'>View Product</a>
                            </p>
                        </div>
                        <div class='footer'>
                            <p>This email was sent because you requested to be notified when this item became available.</p>
                        </div>
                    </div>
                </body>
                </html>";

                _logger.LogInformation($"Sending back-in-stock email to {toEmail}");
                return await SendEmailAsync(toEmail, subject, body);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send back-in-stock notification to {toEmail}: {ex.Message}");
                _logger.LogError($"Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        // Send commission rate update notification to entreprise owner
        public async Task<bool> SendCommissionRateUpdateEmailAsync(string ownerEmail, string ownerName, string entrepriseName, decimal newCommissionRate, string productName = null)
        {
            try
            {
                string subject = "Commission Rate Updated";
                
                string ratePercentage = (newCommissionRate * 100).ToString("F2") + "%";
                string messageIntro;
                
                if (string.IsNullOrEmpty(productName))
                {
                    // Enterprise default rate update
                    messageIntro = $"The platform has updated your entreprise's default commission rate to {ratePercentage}.";
                }
                else
                {
                    // Product-specific rate update
                    messageIntro = $"The platform has updated the commission rate for your product \"{productName}\" to {ratePercentage}.";
                }

                var body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #4f46e5; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                        .rate-info {{ margin: 20px 0; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #4f46e5; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>Commission Rate Update</h2>
                        </div>
                        <div class='content'>
                            <p>Hello {ownerName},</p>
                            
                            <p>{messageIntro}</p>
                            
                            <div class='rate-info'>
                                <p><strong>Entreprise:</strong> {entrepriseName}</p>
                                <p><strong>New Commission Rate:</strong> {ratePercentage}</p>
                                {(!string.IsNullOrEmpty(productName) ? $"<p><strong>Product:</strong> {productName}</p>" : "")}
                            </div>
                            
                            <p>This change affects how your revenue is calculated from future product sales.</p>
                            
                            <p>If you have any questions about this change, please contact platform support.</p>
                        </div>
                        <div class='footer'>
                            <p>This is an automated message. Please do not reply to this email.</p>
                        </div>
                    </div>
                </body>
                </html>";

                return await SendEmailAsync(ownerEmail, subject, body);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send commission update email to {ownerEmail}: {ex.Message}");
                return false;
            }
        }

        // Send welcome email to newsletter subscribers
        public async Task<bool> SendNewsletterWelcomeEmailAsync(string email, List<Product> newProducts, List<Product> discountedProducts)
        {
            try
            {
                _logger.LogInformation($"Preparing to send newsletter welcome email to {email}");
                
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var port = int.Parse(_configuration["EmailSettings:Port"]);
                var username = _configuration["EmailSettings:Username"];
                var password = _configuration["EmailSettings:Password"];
                var senderEmail = _configuration["EmailSettings:SenderEmail"];
                var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";
                
                if (string.IsNullOrEmpty(smtpServer) || string.IsNullOrEmpty(username) || 
                    string.IsNullOrEmpty(password) || string.IsNullOrEmpty(senderEmail))
                {
                    _logger.LogError("Email settings are missing or incomplete");
                    return false;
                }

                var client = new SmtpClient(smtpServer)
                {
                    Port = port,
                    Credentials = new NetworkCredential(username, password),
                    EnableSsl = true
                };

                // Build new products HTML
                var newProductsHtml = "";
                foreach (var product in newProducts)
                {
                    // Format product name for URL (slug)
                    var productSlug = product.Slug ?? product.Name.ToLower().Replace(" ", "-");
                    var productUrl = $"{baseUrl}/product/{productSlug}-{product.Id}";

                    newProductsHtml += $@"
                    <tr>
                        <td style='padding: 10px; border-bottom: 1px solid #e1e1e1;'>
                            <table width='100%' cellspacing='0' cellpadding='0'>
                                <tr>
                                    <td style='vertical-align: top;'>
                                        <table width='100%' cellspacing='0' cellpadding='0'>
                                            <tr>
                                                <td width='70%' style='vertical-align: middle;'>
                                                    <p style='font-weight: 600; color: #333; margin: 0 0 5px 0;'>{product.Name}</p>
                                                    <p style='margin: 5px 0; color: #333;'>{product.Price.ToString("0.000")} TND</p>
                                                </td>
                                                <td width='30%' style='vertical-align: middle; text-align: right;'>
                                                    <a href='{productUrl}' style='display: inline-block; background-color: #4f46e5; color: #ffffff; padding: 6px 12px; text-decoration: none; border-radius: 4px; font-size: 12px;'>View Product</a>
                                                </td>
                                            </tr>
                                        </table>
                                    </td>
                                </tr>
                            </table>
                        </td>
                    </tr>";
                }

                // Build discounted products HTML
                var discountedProductsHtml = "";
                foreach (var product in discountedProducts)
                {
                    // Format product name for URL (slug)
                    var productSlug = product.Slug ?? product.Name.ToLower().Replace(" ", "-");
                    var productUrl = $"{baseUrl}/product/{productSlug}-{product.Id}";
                    
                    // Calculate discount percentage and final price
                    decimal discountPercentage = 0;
                    decimal finalPrice = product.Price;
                    
                    if (product.Discount.HasValue && product.Discount.Value > 0)
                    {
                        discountPercentage = product.Discount.Value;
                        finalPrice = product.Price * (1 - (discountPercentage / 100));
                    }

                    discountedProductsHtml += $@"
                    <tr>
                        <td style='padding: 10px; border-bottom: 1px solid #e1e1e1;'>
                            <table width='100%' cellspacing='0' cellpadding='0'>
                                <tr>
                                    <td style='vertical-align: top;'>
                                        <table width='100%' cellspacing='0' cellpadding='0'>
                                            <tr>
                                                <td width='70%' style='vertical-align: middle;'>
                                                    <p style='font-weight: 600; color: #333; margin: 0 0 5px 0;'>{product.Name}</p>
                                                    <p style='margin: 5px 0; color: #333;'>
                                                        <span style='text-decoration: line-through; color: #888;'>{product.Price.ToString("0.000")} TND</span>
                                                        <span style='color: #ef4444; font-weight: 600;'> -{discountPercentage}%</span>
                                                        <br>
                                                        <span style='font-weight: 600;'>{finalPrice.ToString("0.000")} TND</span>
                                                    </p>
                                                </td>
                                                <td width='30%' style='vertical-align: middle; text-align: right;'>
                                                    <a href='{productUrl}' style='display: inline-block; background-color: #4f46e5; color: #ffffff; padding: 6px 12px; text-decoration: none; border-radius: 4px; font-size: 12px;'>View Product</a>
                                                </td>
                                            </tr>
                                        </table>
                                    </td>
                                </tr>
                            </table>
                        </td>
                    </tr>";
                }

                var body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; margin: 0; padding: 0; }}
                        .container {{ max-width: 600px; margin: 0 auto; }}
                        .header {{ background-color: #4f46e5; color: white; padding: 20px; text-align: center; }}
                        .content {{ padding: 20px; background-color: #f9fafb; }}
                        .section {{ margin-bottom: 30px; background-color: white; border-radius: 8px; padding: 15px; box-shadow: 0 1px 3px rgba(0,0,0,0.1); }}
                        .section-title {{ font-size: 18px; font-weight: 600; margin-bottom: 15px; color: #111827; display: flex; align-items: center; }}
                        .footer {{ text-align: center; padding: 20px; font-size: 12px; color: #6b7280; background-color: #f3f4f6; }}
                        .button {{ display: inline-block; background-color: #4f46e5; color: #ffffff !important; padding: 10px 20px; text-decoration: none; border-radius: 4px; font-weight: 500; margin-top: 15px; }}
                        .message {{ margin: 20px 0; padding: 20px; background-color: #f0f9ff; border-left: 4px solid #3b82f6; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h1>Welcome to Soukify Newsletter!</h1>
                        </div>
                        <div class='content'>
                            <div class='section'>
                                <div class='section-title'>
                                    <span style='margin-right: 8px;'>🆕</span> New Products This Week
                                </div>
                                <table width='100%' cellspacing='0' cellpadding='0'>
                                    {newProductsHtml}
                                </table>
                            </div>
                            
                            <div class='section'>
                                <div class='section-title'>
                                    <span style='margin-right: 8px;'>🔥</span> Hot Promotions
                                </div>
                                <table width='100%' cellspacing='0' cellpadding='0'>
                                    {discountedProductsHtml}
                                </table>
                            </div>
                            
                            <div class='message'>
                                <p style='margin-top: 0;'><strong>💡 You're now subscribed!</strong></p>
                                <p>Expect an update every 2 weeks with new products, offers, and platform updates.</p>
                                <a href='{baseUrl}' class='button'>Visit Soukify</a>
                            </div>
                        </div>
                        <div class='footer'>
                            <p>📬 You're receiving this email because you subscribed on Soukify. You can unsubscribe at any time using the link in future emails.</p>
                            <p><a href='{baseUrl}/unsubscribe?email={Uri.EscapeDataString(email)}' style='color: #6b7280; text-decoration: underline;'>Unsubscribe</a></p>
                            <p>&copy; {DateTime.Now.Year} Soukify. All rights reserved.</p>
                        </div>
                    </div>
                </body>
                </html>";

                var subject = "Welcome to Soukify Newsletter!";

                var mailMessage = new MailMessage
                {
                    From = new MailAddress(senderEmail),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = true
                };

                mailMessage.To.Add(email);
                await client.SendMailAsync(mailMessage);
                _logger.LogInformation($"Newsletter welcome email sent successfully to {email}");

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send newsletter welcome email to {email}: {ex.Message}");
                if (ex.InnerException != null)
                {
                    _logger.LogError($"Inner exception: {ex.InnerException.Message}");
                }
                return false;
            }
        }

        // Send unsubscribe confirmation email
        public async Task<bool> SendUnsubscribeConfirmationEmailAsync(string email)
        {
            try
            {
                _logger.LogInformation($"Preparing to send unsubscribe confirmation email to {email}");
                
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var port = int.Parse(_configuration["EmailSettings:Port"]);
                var username = _configuration["EmailSettings:Username"];
                var password = _configuration["EmailSettings:Password"];
                var senderEmail = _configuration["EmailSettings:SenderEmail"];
                var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";
                
                if (string.IsNullOrEmpty(smtpServer) || string.IsNullOrEmpty(username) || 
                    string.IsNullOrEmpty(password) || string.IsNullOrEmpty(senderEmail))
                {
                    _logger.LogError("Email settings are missing or incomplete");
                    return false;
                }

                var client = new SmtpClient(smtpServer)
                {
                    Port = port,
                    Credentials = new NetworkCredential(username, password),
                    EnableSsl = true
                };

                var body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; margin: 0; padding: 0; }}
                        .container {{ max-width: 600px; margin: 0 auto; }}
                        .header {{ background-color: #4f46e5; color: white; padding: 15px; text-align: center; }}
                        .content {{ padding: 20px; background-color: #f9fafb; }}
                        .message {{ margin: 20px 0; padding: 20px; background-color: #f0f9ff; border-left: 4px solid #3b82f6; }}
                        .footer {{ text-align: center; padding: 20px; font-size: 12px; color: #6b7280; background-color: #f3f4f6; }}
                        .button {{ display: inline-block; background-color: #4f46e5; color: #ffffff !important; padding: 10px 20px; text-decoration: none; border-radius: 4px; font-weight: 500; margin-top: 15px; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>Unsubscribe Confirmation</h2>
                        </div>
                        <div class='content'>
                            <div class='message'>
                                <p>We're sorry to see you go. You have been successfully unsubscribed from our newsletter.</p>
                                <p>If you ever change your mind, we'll be here. 🫶</p>
                                <a href='{baseUrl}/#newsletter' class='button'>Subscribe Again</a>
                            </div>
                        </div>
                        <div class='footer'>
                            <p>&copy; {DateTime.Now.Year} Soukify. All rights reserved.</p>
                        </div>
                    </div>
                </body>
                </html>";

                var subject = "Unsubscribe Confirmation";

                var mailMessage = new MailMessage
                {
                    From = new MailAddress(senderEmail),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = true
                };

                mailMessage.To.Add(email);
                await client.SendMailAsync(mailMessage);
                _logger.LogInformation($"Unsubscribe confirmation email sent successfully to {email}");

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Failed to send unsubscribe confirmation email to {email}: {ex.Message}");
                if (ex.InnerException != null)
                {
                    _logger.LogError($"Inner exception: {ex.InnerException.Message}");
                }
                return false;
            }
        }
    }
}
