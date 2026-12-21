import { Component, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';

const ALLOWED_DOMAINS = ['pharmacy.com', 'gmail.com', 'yahoo.com', 'capgemini.com', 'outlook.com'];

function allowedEmailDomainValidator(control: AbstractControl): ValidationErrors | null {
  const value = (control.value || '').trim().toLowerCase();
  if (!value || !value.includes('@')) return null;
  const domain = value.split('@')[1];
  return ALLOWED_DOMAINS.includes(domain) ? null : { allowedDomain: true };
}

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <div class="auth-page">
      <div class="auth-card">
        <div class="auth-header">
          <div class="auth-logo">Rx</div>
          <h1>Doctor Registration</h1>
          <p>Create your PharmaCare Doctor account</p>
        </div>

        @if (errorMsg()) {
          <div class="alert alert-error">{{ errorMsg() }}</div>
        }

        <form [formGroup]="form" (ngSubmit)="onSubmit()">
          <div class="form-group">
            <label class="form-label" for="name">Full Name</label>
            <input
              id="name"
              type="text"
              class="form-control"
              formControlName="name"
              placeholder="Dr. Ananya Sharma"
            />
            @if (form.controls.name.touched && form.controls.name.invalid) {
              <span class="form-error">3–100 letters with single spaces only (no digits or symbols).</span>
            }
          </div>

          <div class="form-group">
            <label class="form-label" for="email">Email Address</label>
            <input
              id="email"
              type="email"
              class="form-control"
              formControlName="email"
              placeholder="name@pharmacy.com"
            />
            @if (form.controls.email.touched && form.controls.email.hasError('allowedDomain')) {
              <span class="form-error">Allowed domains: pharmacy.com, gmail.com, yahoo.com, capgemini.com, outlook.com.</span>
            } @else if (form.controls.email.touched && form.controls.email.invalid) {
              <span class="form-error">Enter a valid email address (max 150 chars).</span>
            }
          </div>

          <div class="form-group">
            <label class="form-label" for="phoneNumber">Phone Number</label>
            <input
              id="phoneNumber"
              type="tel"
              class="form-control"
              formControlName="phoneNumber"
              placeholder="9876543210"
            />
            @if (form.controls.phoneNumber.touched && form.controls.phoneNumber.invalid) {
              <span class="form-error">Enter a valid 10-digit Indian mobile number starting with 6–9.</span>
            }
          </div>

          <div class="form-group">
            <label class="form-label" for="password">Password</label>
            <input
              id="password"
              type="password"
              class="form-control"
              formControlName="password"
              placeholder="Min 8 chars, upper, lower, digit, symbol"
            />
            @if (form.controls.password.touched && form.controls.password.invalid) {
              <span class="form-error">8–64 chars with uppercase, lowercase, digit, special character, and no spaces.</span>
            }
          </div>

          <button type="submit" class="btn btn-primary auth-submit" [disabled]="loading()">
            {{ loading() ? 'Creating account...' : 'Register' }}
          </button>
        </form>

        <div class="auth-footer">
          Already registered? <a routerLink="/login">Sign in</a>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .auth-page {
      min-height: 100vh;
      display: flex;
      align-items: center;
      justify-content: center;
      padding: 1.5rem;
      background: linear-gradient(135deg, #0f172a 0%, #134e4a 100%);
    }
    .auth-card {
      width: 100%;
      max-width: 440px;
      background: var(--surface);
      border-radius: 16px;
      padding: 2rem;
      box-shadow: var(--shadow-lg);
    }
    .auth-header {
      text-align: center;
      margin-bottom: 1.4rem;
    }
    .auth-logo {
      width: 48px;
      height: 48px;
      margin: 0 auto 0.75rem;
      border-radius: 12px;
      background: var(--primary);
      color: #ffffff;
      display: flex;
      align-items: center;
      justify-content: center;
      font-weight: 800;
      font-size: 1.25rem;
    }
    .auth-header h1 {
      font-size: 1.45rem;
      font-weight: 800;
    }
    .auth-header p {
      color: var(--slate-500);
      font-size: 0.875rem;
      margin: 0.3rem 0 0;
    }
    .auth-submit {
      width: 100%;
      padding: 0.7rem;
      margin-top: 0.4rem;
    }
    .auth-footer {
      text-align: center;
      margin-top: 1.25rem;
      font-size: 0.85rem;
      color: var(--slate-600);
    }
    .auth-footer a {
      font-weight: 600;
    }
  `],
})
export class RegisterComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  readonly loading = signal(false);
  readonly errorMsg = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(100), Validators.pattern(/^[A-Za-z]+(?: [A-Za-z]+)*$/)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150), allowedEmailDomainValidator]],
    phoneNumber: ['', [Validators.required, Validators.pattern(/^[6-9]\d{9}$/)]],
    password: [
      '',
      [
        Validators.required,
        Validators.minLength(8),
        Validators.maxLength(64),
        Validators.pattern(/^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z\d\s])\S{8,64}$/),
      ],
    ],
  });

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.loading.set(true);
    this.errorMsg.set(null);

    this.authService.register(this.form.getRawValue()).subscribe({
      next: (res) => {
        this.loading.set(false);
        this.toast.success(`Account created! Welcome, ${res.name}.`);
        this.router.navigate(['/doctor/dashboard']);
      },
      error: (err) => {
        this.loading.set(false);
        this.errorMsg.set(extractApiError(err, 'Registration failed.'));
      },
    });
  }
}
