import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { SupplierDto } from '../../core/models/drug.model';
import { SupplierService } from '../../core/services/supplier.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';

@Component({
  selector: 'app-admin-suppliers',
  standalone: true,
  imports: [ReactiveFormsModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Supplier Management</h1>
        <p class="page-subtitle">Manage pharmaceutical suppliers and contact details</p>
      </div>
      <button type="button" class="btn btn-primary" (click)="openCreate()">+ Add Supplier</button>
    </div>

    <div class="card">
      @if (loading()) {
        <div class="loading-state">Loading suppliers...</div>
      } @else if (suppliers().length === 0) {
        <div class="empty-state">No suppliers registered yet.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>Supplier Name</th>
                <th>Email</th>
                <th>Phone</th>
                <th>Address</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (s of suppliers(); track s.supplierId) {
                <tr>
                  <td>#{{ s.supplierId }}</td>
                  <td><strong>{{ s.supplierName }}</strong></td>
                  <td>{{ s.email }}</td>
                  <td>{{ s.phoneNumber }}</td>
                  <td>{{ s.address }}</td>
                  <td>
                    <div class="actions-cell">
                      <button type="button" class="btn btn-secondary btn-sm" (click)="openEdit(s)">Edit</button>
                      <button type="button" class="btn btn-danger btn-sm" (click)="deleteSupplier(s)">Delete</button>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>

    @if (modalOpen()) {
      <div class="modal-backdrop">
        <div class="modal-card">
          <div class="modal-header">
            <h2 class="card-title">{{ editingSupplier() ? 'Edit Supplier' : 'Add Supplier' }}</h2>
            <button type="button" class="btn btn-secondary btn-sm" (click)="modalOpen.set(false)">✕</button>
          </div>

          @if (formError()) {
            <div class="alert alert-error">{{ formError() }}</div>
          }

          <form [formGroup]="form" (ngSubmit)="saveSupplier()">
            <div class="form-group">
              <label class="form-label">Supplier Name</label>
              <input type="text" class="form-control" formControlName="supplierName" placeholder="MedLife Pharma" />
            </div>
            <div class="form-group">
              <label class="form-label">Email</label>
              <input type="email" class="form-control" formControlName="email" placeholder="orders@medlife.com" />
            </div>
            <div class="form-group">
              <label class="form-label">Phone Number (10 digits starting with 6–9)</label>
              <input type="tel" class="form-control" formControlName="phoneNumber" placeholder="9876543210" />
            </div>
            <div class="form-group">
              <label class="form-label">Address</label>
              <textarea rows="2" class="form-control" formControlName="address"></textarea>
            </div>

            <div class="modal-footer">
              <button type="button" class="btn btn-secondary" (click)="modalOpen.set(false)">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="saving()">
                {{ saving() ? 'Saving...' : 'Save Supplier' }}
              </button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
})
export class AdminSuppliersComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly supplierService = inject(SupplierService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly modalOpen = signal(false);
  readonly formError = signal<string | null>(null);
  readonly editingSupplier = signal<SupplierDto | null>(null);
  readonly suppliers = signal<SupplierDto[]>([]);

  readonly form = this.fb.nonNullable.group({
    supplierName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(150)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150)]],
    phoneNumber: ['', [Validators.required, Validators.pattern(/^[6-9]\d{9}$/)]],
    address: ['', [Validators.required, Validators.minLength(5), Validators.maxLength(300)]],
  });

  ngOnInit(): void {
    this.loadSuppliers();
  }

  loadSuppliers(): void {
    this.loading.set(true);
    this.supplierService.getAll().subscribe({
      next: (list) => {
        this.suppliers.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load suppliers.'));
      },
    });
  }

  openCreate(): void {
    this.editingSupplier.set(null);
    this.formError.set(null);
    this.form.reset({ supplierName: '', email: '', phoneNumber: '', address: '' });
    this.modalOpen.set(true);
  }

  openEdit(s: SupplierDto): void {
    this.editingSupplier.set(s);
    this.formError.set(null);
    this.form.patchValue({
      supplierName: s.supplierName,
      email: s.email,
      phoneNumber: s.phoneNumber,
      address: s.address,
    });
    this.modalOpen.set(true);
  }

  saveSupplier(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please fill all fields with valid values.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const payload = this.form.getRawValue();
    const editing = this.editingSupplier();

    const req$ = editing
      ? this.supplierService.update(editing.supplierId, payload)
      : this.supplierService.create(payload);

    req$.subscribe({
      next: () => {
        this.saving.set(false);
        this.modalOpen.set(false);
        this.toast.success(editing ? 'Supplier updated.' : 'Supplier added.');
        this.loadSuppliers();
      },
      error: (err) => {
        this.saving.set(false);
        this.formError.set(extractApiError(err, 'Failed to save supplier.'));
      },
    });
  }

  deleteSupplier(s: SupplierDto): void {
    if (!confirm(`Delete supplier "${s.supplierName}"?`)) return;
    this.supplierService.delete(s.supplierId).subscribe({
      next: () => {
        this.toast.success('Supplier deleted.');
        this.loadSuppliers();
      },
      error: (err) => this.toast.error(extractApiError(err, 'Could not delete supplier.')),
    });
  }
}
