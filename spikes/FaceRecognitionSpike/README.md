# Face recognition spike

Status: **measured on adults; children not measured**.

A throw-away experiment for
[ADR-0009](../../docs/adr/0009-local-face-recognition.md): can SFace tell the
people in family photos apart well enough to suggest names? It is not part of
`AlbumManager.slnx`, and CI does not build it.

## Files

| File | Purpose |
|---|---|
| `FacePipeline.cs` | YuNet with landmarks, the alignment, and SFace on ONNX Runtime. |
| `Evaluation.cs` | Grouping, the name test and their scores. |
| `Program.cs` | `embed`: landmarks and embeddings of every face. `evaluate`: totals for a labelled folder; writes nothing. |
| `sface_reference.py` | Compares the output of `embed` with OpenCV's `FaceDetectorYN` and `FaceRecognizerSF`. |

## Running

```powershell
cd spikes/FaceRecognitionSpike
dotnet run -c Release -- embed <photoFolder> <outDir> bin/models/face_recognition_sface_2021dec.onnx
python sface_reference.py <photoFolder> <outDir>/faces.json ../../scripts/crop/models/face_detection_yunet_2023mar.onnx bin/models/face_recognition_sface_2021dec.onnx
dotnet run -c Release -- evaluate <labelledFolder> bin/models/face_recognition_sface_2021dec.onnx
```

Python needs `scripts/requirements.txt`. OpenCV cannot open a model from a path
with non-ASCII characters. `faces.json` holds embeddings and file names, so
delete it after a run on personal photos.

A labelled folder has one subfolder per person. An optional `people.csv` in it
(`<subfolder>;twins`) marks related people: their pairs are reported separately,
and the scores are repeated with only one of them. An optional `faces.csv`
(`<subfolder>/<file>;<session>;<x>;<y>`) marks the person's face in a group photo
by its centre, in fractions of the image, and the occasion of the photo. A last
argument of `evaluate` chooses the detection pass (`largest`, `score`, `1280`,
`2560`).

## Questions

1. Does the C# port give the same embeddings as OpenCV's `FaceRecognizerSF`?
2. How well are people separated, and at which threshold?
3. How much worse is it for children, relatives, and small, blurred or turned faces?
4. How long does a face take, and is the quantized model good enough?

## Model

From the [OpenCV Zoo](https://github.com/opencv/opencv_zoo/tree/main/models/face_recognition_sface),
Apache-2.0 according to its directory:

| File | Bytes | SHA-256 |
|---|---|---|
| `face_recognition_sface_2021dec.onnx` | 38,696,353 | `0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79` |
| `face_recognition_sface_2021dec_int8.onnx` | 9,896,933 | `2b0e941e6f16cc048c20aee0c8e31f569118f65d702914540f7bfdc14048d78a` |

The files go into `bin/` (ignored by git), and their hashes are checked before use.

## Method

1. Detect faces with YuNet and read its five landmarks.
2. Align each face to 112×112 with a similarity transform to the reference
   points of OpenCV's `FaceRecognizerSF`.
3. Run SFace: RGB, values 0–255, no normalization.
4. Compare embeddings by cosine similarity.
5. Group the faces without using the labels, then compare the groups with them.
6. Name test: take 3 confirmed faces per person and suggest a name for the rest.
   People left out of the named set check that strangers stay unnamed.

## Photos

- **Technical check**: public-domain photos only, starting with
  `tests/fixtures/faces_apollo11.jpg`. Enough to answer question 1, not 2 or 3.
- **Quality check**: a local folder chosen by its owner, with the consent of the
  people in it (for children, of a parent). One subfolder per person, at least
  5 people with 10 photos each, preferably including relatives and children of
  different ages. The largest face counts as the person if it is at least twice
  the size of the next one; other group photos are left out and counted.

- **Exception, 2026-12-22**: official NASA photos of astronauts, public figures,
  were used instead of consented private photos. They were used only locally, to
  measure and not to train, and were deleted afterwards.

The photos are only read, and nothing is uploaded. Photos, face crops,
embeddings, names and file names are never committed; results are published only
as totals, with people as P1, P2, … The output folder is deleted afterwards.

## Targets

Set before measuring, so that the result decides and not the other way round:

| Measure | Target |
|---|---|
| Cosine similarity of the C# and OpenCV embeddings of the same face | ≥ 0.99 |
| Pairs grouped together that are the same person (precision) | ≥ 98 % |
| Pairs of the same person that are grouped together (recall) | ≥ 80 % |
| Suggested names that are right | ≥ 95 % |
| Strangers given a name | ≤ 5 % |
| Embedding time per face, x64 CPU | ≤ 50 ms |

Precision matters more than recall: merging two groups is one click, while
picking a wrong face out of a group is tedious. Children and relatives are also
reported separately, so that a good average cannot hide a bad result. A small
photo set gives only a rough estimate, so the number of faces and people is
reported with every result.

## Results

### Technical check (2026-12-22, Windows 11 x64, i7-1165G7, ONNX Runtime 1.32.0, OpenCV 5.1.0)

On `faces_apollo11.jpg` and three copies of it (half size, triple size, rotated
by 20°): 13 detections, 12 of the three faces and one false.

| Check | Full model | Quantized (int8) |
|---|---|---|
| Same landmarks, C# against OpenCV: lowest cosine similarity | 1.00000 | 0.99388 |
| Embedding time per face, median / 95 % | 21.5 / 27.4 ms | 128.3 / 157.6 ms |
| Size | 38.7 MB | 9.9 MB |

- **Question 1: yes.** Both models meet the ≥ 0.99 target. With each side's own
  landmarks from the same detection pass, the full model stays at ≥ 0.995; the
  rest comes from the different resize filters.
- **The quantized model is out** as it is: about 6 times slower here and over the
  50 ms target. Arm64 was not measured.
- **The detection pass matters.** The landmarks of one face differ by up to 29 px
  between the 1280 and 2560 px passes, and the embeddings of the *same face in the
  same photo* then have a similarity of only 0.75–0.97. The app keeps the larger
  box, which is not necessarily the better one for recognition. The quality check
  has to compare ways of choosing the pass (it did, see below).
- Halving large faces before the alignment changes the embedding little
  (≥ 0.985). `evaluate` does it, `embed` reports both.
- The false detection was a small patch with a score of 0.75, so recognition may
  need a stricter score or size limit than cropping.

`evaluate` was only tried on 24 altered copies of the same three faces, to see
that it runs. Copies of one photo say nothing about recognition, so those numbers
are not results.

### Quality check (2026-12-22, full model)

77 faces of 9 adults, 5 to 17 each, from 1996 to 2026, in NASA photos at most
1920 px wide. P1 and P2 are identical twins. The labels come from the photo
captions, not from the model; group photos were marked by hand. The set includes
profiles, sunglasses, a helmet visor and faces upside down.

At a similarity of 0.363, OpenCV's default, fixed before this run:

| Measure | Target | Without the second twin (8 people) | All 9 people |
|---|---|---|---|
| Group precision | ≥ 98 % | 99.6 % | **73.7 %** |
| Group recall | ≥ 80 % | 80.1 % | **79.6 %** |
| Suggested names that are right | ≥ 95 % | 100 % | 97.1 % |
| Strangers given a name | ≤ 5 % | 0 % | **31.2 %** |
| Known faces given a name | none set | 80.2 % | 81.8 % |

Bold: target missed.

| Pairs | Number | Median similarity | At 0.363 or more |
|---|---|---|---|
| Same person, same day | 68 | 0.75 | 94.1 % |
| Same person, other day | 294 | 0.54 | 75.9 % |
| The twins | 119 | 0.50 | 81.5 % |
| Different, unrelated people | 2445 | 0.16 | 0.2 % |

- **Question 2: unrelated adults are separated well**, and the default threshold
  suits these photos. Recall only just meets its target.
- **Question 3, relatives: identical twins are not told apart.** They are as
  similar to each other as one person on two days. No threshold fixes this: 0.60
  avoids mixing them but finds only 47 % of the pairs. Ordinary siblings were not
  measured.
- **Question 3, difficult faces**: about one known face in five gets no name.
- **The detection pass matters less than the technical check suggested.** At 0.363
  the choices `largest`, `score` and `1280` differ by at most 1.2 percentage
  points. Using only the 2560 px pass raised recall to 88.6 % but missed 2 of 77
  faces and mixed the twins more.

Limits: few people, many photos from the same few events, mostly professional
light, and smaller images than the app's full-resolution decode. The figures are a
rough estimate. **Children were not measured**, although family photos are full of
them; that needs photos used with a parent's consent. Published results for other
models are in [ADR-0009](../../docs/adr/0009-local-face-recognition.md).
