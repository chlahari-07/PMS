import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import {
  AuthResponseDto,
  AuthSession,
  LoginDto,
  RegisterDto,
  UserDto,
  UserRole,
} from '../models/auth.model';

const STORAGE_KEY = 'pms_auth_session';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly baseUrl = '/api/auth';

  private readonly sessionSignal = signal<AuthSession | null>(this.loadSession());

  readonly session = this.sessionSignal.asReadonly();
  readonly isAuthenticated = computed(() => {
    const s = this.sessionSignal();
    if (!s?.token) return false;
    if (s.exp && Date.now() >= s.exp * 1000) {
      return false;
    }
    return true;
  });
  readonly userRole = computed<UserRole | null>(() => this.sessionSignal()?.role ?? null);
  readonly token = computed<string | null>(() => this.sessionSignal()?.token ?? null);

  login(dto: LoginDto): Observable<AuthResponseDto> {
    return this.http.post<AuthResponseDto>(`${this.baseUrl}/login`, dto).pipe(
      tap((res) => this.saveAuthResponse(res))
    );
  }

  register(dto: RegisterDto): Observable<AuthResponseDto> {
    return this.http.post<AuthResponseDto>(`${this.baseUrl}/register`, dto).pipe(
      tap((res) => this.saveAuthResponse(res))
    );
  }

  getProfile(): Observable<UserDto> {
    return this.http.get<UserDto>(`${this.baseUrl}/profile`);
  }

  getAllUsers(): Observable<UserDto[]> {
    return this.http.get<UserDto[]>(`${this.baseUrl}/users`);
  }

  getUserById(userId: number): Observable<UserDto> {
    return this.http.get<UserDto>(`${this.baseUrl}/users/${userId}`);
  }

  validateDoctor(doctorId: number): Observable<boolean> {
    return this.http.get<boolean>(`${this.baseUrl}/validate-doctor/${doctorId}`);
  }

  logout(redirect = true): void {
    localStorage.removeItem(STORAGE_KEY);
    this.sessionSignal.set(null);
    if (redirect) {
      this.router.navigate(['/login']);
    }
  }

  private saveAuthResponse(res: AuthResponseDto): void {
    const payload = this.decodeJwtPayload(res.token);
    const session: AuthSession = {
      userId: res.userId,
      name: res.name,
      email: res.email,
      role: res.role,
      token: res.token,
      exp: typeof payload?.['exp'] === 'number' ? payload['exp'] : undefined,
    };
    localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    this.sessionSignal.set(session);
  }

  private loadSession(): AuthSession | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (!raw) return null;
      const parsed = JSON.parse(raw) as AuthSession;
      if (!parsed?.token) return null;
      if (parsed.exp && Date.now() >= parsed.exp * 1000) {
        localStorage.removeItem(STORAGE_KEY);
        return null;
      }
      return parsed;
    } catch {
      localStorage.removeItem(STORAGE_KEY);
      return null;
    }
  }

  private decodeJwtPayload(token: string): Record<string, unknown> | null {
    try {
      const parts = token.split('.');
      if (parts.length !== 3) return null;
      const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
      const json = decodeURIComponent(
        atob(base64)
          .split('')
          .map((c) => '%' + ('00' + c.charCodeAt(0).toString(16)).slice(-2))
          .join('')
      );
      return JSON.parse(json) as Record<string, unknown>;
    } catch {
      return null;
    }
  }
}
