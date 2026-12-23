import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { DrugDto } from '../../../core/models/drug.model';
import { DrugService } from '../../../core/services/drug.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-admin-drugs',
  standalone: true,
  imports: [FormsModule, ReactiveFormsModule, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './admin-drugs.component.html',
})
export class AdminDrugsComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly drugService = inject(DrugService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly modalOpen = signal(false);
  readonly formError = signal<string | null>(null);
  readonly editingDrug = signal<DrugDto | null>(null);
  readonly drugs = signal<DrugDto[]>([]);
  searchTerm = '';

  readonly form = this.fb.nonNullable.group({
    drugName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(150)]],
    description: ['', [Validators.maxLength(500)]],
    price: [10, [Validators.required, Validators.min(0.01)]],
    quantity: [50, [Validators.required, Validators.min(1)]],
    minimumStockQuantity: [20, [Validators.required, Validators.min(5)]],
    manufacturingDate: ['', Validators.required],
    expiryDate: ['', Validators.required],
    isAvailable: [true],
  });

  ngOnInit(): void {
    this.loadDrugs();
  }

  loadDrugs(): void {
    this.loading.set(true);
    this.drugService.getAll().subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load drugs.'));
      },
    });
  }

  onSearch(): void {
    if (!this.searchTerm.trim()) {
      this.loadDrugs();
      return;
    }
    this.loading.set(true);
    this.drugService.search(this.searchTerm).subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Search failed.'));
      },
    });
  }

  resetSearch(): void {
    this.searchTerm = '';
    this.loadDrugs();
  }

  openCreate(): void {
    this.editingDrug.set(null);
    this.formError.set(null);
    this.form.reset({
      drugName: '',
      description: '',
      price: 10,
      quantity: 50,
      minimumStockQuantity: 20,
      manufacturingDate: '',
      expiryDate: '',
      isAvailable: true,
    });
    this.modalOpen.set(true);
  }

  openEdit(d: DrugDto): void {
    this.editingDrug.set(d);
    this.formError.set(null);
    this.form.patchValue({
      drugName: d.drugName,
      description: d.description ?? '',
      price: d.price,
      quantity: d.quantity,
      minimumStockQuantity: d.minimumStockQuantity,
      manufacturingDate: d.manufacturingDate.slice(0, 10),
      expiryDate: d.expiryDate.slice(0, 10),
      isAvailable: d.isAvailable,
    });
    this.modalOpen.set(true);
  }

  closeModal(): void {
    this.modalOpen.set(false);
  }

  saveDrug(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please fill all required fields with valid values.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const payload = this.form.getRawValue();
    const editing = this.editingDrug();

    const req$ = editing
      ? this.drugService.update(editing.drugId, payload)
      : this.drugService.create(payload);

    req$.subscribe({
      next: () => {
        this.saving.set(false);
        this.modalOpen.set(false);
        this.toast.success(editing ? 'Drug updated successfully.' : 'Drug created successfully.');
        this.loadDrugs();
      },
      error: (err) => {
        this.saving.set(false);
        this.formError.set(extractApiError(err, 'Failed to save drug.'));
      },
    });
  }

  deleteDrug(d: DrugDto): void {
    if (!confirm(`Delete "${d.drugName}"?`)) return;
    this.drugService.delete(d.drugId).subscribe({
      next: () => {
        this.toast.success(`"${d.drugName}" deleted.`);
        this.loadDrugs();
      },
      error: (err) => this.toast.error(extractApiError(err, 'Could not delete drug.')),
    });
  }
}
