import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { UserDto } from '../../core/models/auth.model';
import { AuthService } from '../../core/services/auth.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-doctor-profile',
  standalone: true,
  imports: [DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">My Profile</h1>
        <p class="page-subtitle">Your registered account details</p>
      </div>
    </div>

    @if (loading()) {
      <div class="card loading-state">Loading profile...</div>
    } @else if (errorMsg()) {
      <div class="alert alert-error">{{ errorMsg() }}</div>
    } @else if (profile(); as p) {
      <div class="card" style="max-width: 640px;">
        <div class="profile-head">
          <div class="profile-avatar">{{ p.name.charAt(0).toUpperCase() }}</div>
          <div>
            <h2 style="margin-bottom: 0.25rem;">{{ p.name }}</h2>
            <app-status-badge [status]="p.isActive ? 'Active' : 'Inactive'" />
          </div>
        </div>

        <div class="profile-grid">
          <div class="profile-row">
            <span class="text-muted">User ID</span>
            <strong>#{{ p.userId }}</strong>
          </div>
          <div class="profile-row">
            <span class="text-muted">Email</span>
            <strong>{{ p.email }}</strong>
          </div>
          <div class="profile-row">
            <span class="text-muted">Phone Number</span>
            <strong>{{ p.phoneNumber }}</strong>
          </div>
          <div class="profile-row">
            <span class="text-muted">Role</span>
            <strong>{{ p.role }}</strong>
          </div>
          <div class="profile-row">
            <span class="text-muted">Joined On</span>
            <strong>{{ p.createdDate | date:'mediumDate' }}</strong>
          </div>
        </div>
      </div>
    }
  `,
  styles: [`
    .profile-head {
      display: flex;
      align-items: center;
      gap: 1rem;
      padding-bottom: 1.25rem;
      margin-bottom: 1.25rem;
      border-bottom: 1px solid var(--slate-200);
    }
    .profile-avatar {
      width: 56px;
      height: 56px;
      border-radius: 50%;
      background: var(--primary);
      color: #ffffff;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 1.5rem;
      font-weight: 800;
    }
    .profile-grid {
      display: flex;
      flex-direction: column;
      gap: 0.9rem;
    }
    .profile-row {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding-bottom: 0.6rem;
      border-bottom: 1px solid var(--slate-100);
    }
  `],
})
export class DoctorProfileComponent implements OnInit {
  private readonly authService = inject(AuthService);

  readonly loading = signal(true);
  readonly errorMsg = signal<string | null>(null);
  readonly profile = signal<UserDto | null>(null);

  ngOnInit(): void {
    this.authService.getProfile().subscribe({
      next: (u) => {
        this.profile.set(u);
        this.loading.set(false);
      },
      error: (err) => {
        this.errorMsg.set(extractApiError(err, 'Failed to load profile.'));
        this.loading.set(false);
      },
    });
  }
}
