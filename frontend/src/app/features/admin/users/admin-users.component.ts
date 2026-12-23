import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { UserDto } from '../../../core/models/auth.model';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-admin-users',
  standalone: true,
  imports: [FormsModule, DatePipe, StatusBadgeComponent],
  templateUrl: './admin-users.component.html',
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
