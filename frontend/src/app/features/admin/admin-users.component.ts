import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { UserDto } from '../../core/models/auth.model';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-admin-users',
  standalone: true,
  imports: [FormsModule, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">User Management</h1>
        <p class="page-subtitle">View registered Admin and Doctor accounts and validate Doctors</p>
      </div>
    </div>

    <div class="card mb-2">
      <div class="toolbar" style="margin-bottom: 0;">
        <input
          type="text"
          class="form-control search-input"
          placeholder="Filter by name or email..."
          [ngModel]="searchTerm()"
          (ngModelChange)="searchTerm.set($event)"
        />
        <select class="form-control" style="max-width: 180px;" [ngModel]="roleFilter()" (ngModelChange)="roleFilter.set($event)">
          <option value="All">All Roles</option>
          <option value="Doctor">Doctors</option>
          <option value="Admin">Admins</option>
        </select>
      </div>
    </div>

    <div class="card">
      @if (loading()) {
        <div class="loading-state">Loading users...</div>
      } @else if (filteredUsers().length === 0) {
        <div class="empty-state">No users found.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>Name</th>
                <th>Email</th>
                <th>Phone</th>
                <th>Role</th>
                <th>Status</th>
                <th>Created</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (u of filteredUsers(); track u.userId) {
                <tr>
                  <td>#{{ u.userId }}</td>
                  <td><strong>{{ u.name }}</strong></td>
                  <td>{{ u.email }}</td>
                  <td>{{ u.phoneNumber }}</td>
                  <td><span class="badge badge-info">{{ u.role }}</span></td>
                  <td><app-status-badge [status]="u.isActive ? 'Active' : 'Inactive'" /></td>
                  <td>{{ u.createdDate | date:'mediumDate' }}</td>
                  <td>
                    @if (u.role === 'Doctor') {
                      <button type="button" class="btn btn-secondary btn-sm" (click)="validateDoctor(u)">
                        Validate Doctor
                      </button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
})
export class AdminUsersComponent implements OnInit {
  private readonly authService = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly users = signal<UserDto[]>([]);
  readonly searchTerm = signal('');
  readonly roleFilter = signal<'All' | 'Doctor' | 'Admin'>('All');

  readonly filteredUsers = computed(() => {
    const q = this.searchTerm().trim().toLowerCase();
    const role = this.roleFilter();
    return this.users().filter((u) => {
      const matchesRole = role === 'All' || u.role === role;
      const matchesText =
        !q || u.name.toLowerCase().includes(q) || u.email.toLowerCase().includes(q);
      return matchesRole && matchesText;
    });
  });

  ngOnInit(): void {
    this.authService.getAllUsers().subscribe({
      next: (list) => {
        this.users.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load users.'));
      },
    });
  }

  validateDoctor(u: UserDto): void {
    this.authService.validateDoctor(u.userId).subscribe({
      next: (isValid) => {
        if (isValid) {
          this.toast.success(`Doctor #${u.userId} (${u.name}) is valid and active.`);
        } else {
          this.toast.warning(`Doctor #${u.userId} validation returned false.`);
        }
      },
      error: (err) => this.toast.error(extractApiError(err, 'Doctor validation failed.')),
    });
  }
}
