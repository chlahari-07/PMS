import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { UserDto } from '../../../core/models/auth.model';
import { AuthService } from '../../../core/services/auth.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-doctor-profile',
  standalone: true,
  imports: [DatePipe, StatusBadgeComponent],
  templateUrl: './doctor-profile.component.html',
  styleUrl: './doctor-profile.component.css',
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
